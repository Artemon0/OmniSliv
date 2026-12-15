package app.omnisliv.companion;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.Proxy;
import java.net.URI;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.security.MessageDigest;
import java.security.cert.CertificateFactory;
import java.security.cert.X509Certificate;
import java.util.Base64;
import javax.net.ssl.HttpsURLConnection;
import javax.net.ssl.SSLContext;
import javax.net.ssl.SSLSocketFactory;
import javax.net.ssl.TrustManagerFactory;

final class PhoneLink {
    static final String VERSION = "0.2.3";
    private static final String PREFIX = "omnidesk://link?d=";
    private static final int MAX_RESPONSE = 64 * 1024;
    private final URI base;
    private final SSLSocketFactory tls;
    private final String token;

    private PhoneLink(String host, int port, byte[] root, String token) throws Exception {
        if (!isLanIpv4(host) || port < 1 || port > 65535)
            throw new IOException("В приглашении нет подходящего адреса ПК в локальной сети.");
        base = new URI("https", null, host, port, null, null, null);
        tls = trustOnly(root);
        this.token = token;
    }

    static boolean isInvitation(String text) {
        return text != null && text.startsWith(PREFIX) && text.length() <= 4096;
    }

    static JSONObject pair(String link, String phoneName, String androidVersion) throws Exception {
        if (!isInvitation(link))
            throw new IOException("Вставьте приглашение, скопированное из OmniSliv на ПК.");
        JSONObject invitation = new JSONObject(new String(
                Base64.getUrlDecoder().decode(link.substring(PREFIX.length())), StandardCharsets.UTF_8));
        if (invitation.getInt("v") != 1)
            throw new IOException("Создайте QR-код «OmniSliv для Android» на ПК.");
        String code = invitation.getString("c");
        if (!code.matches("[A-Z2-9]{8}"))
            throw new IOException("Неверный формат кода.");
        String fingerprint = invitation.getString("f");
        if (!fingerprint.matches("[a-f0-9]{64}"))
            throw new IOException("Неверный отпечаток сертификата.");
        int port = invitation.getInt("p");
        if (port < 1 || port > 65535) throw new IOException("Неверный порт ПК.");
        JSONArray hosts = invitation.getJSONArray("h");
        JSONObject body = new JSONObject().put("code", code).put("name", phoneName)
                .put("android", androidVersion).put("appVersion", VERSION);
        IOException unavailable = null;
        IOException pinError = null;
        for (int i = 0; i < Math.min(hosts.length(), 2); i++) {
            String host = hosts.getString(i);
            if (!isLanIpv4(host))
                continue;
            PhoneLink endpoint;
            byte[] root;
            try {
                root = invitation.has("a") ? Base64.getDecoder().decode(invitation.getString("a"))
                        : fetchPublicRoot(host, port);
                try {
                    verifyFingerprint(root, fingerprint);
                } catch (IOException mismatch) {
                    pinError = mismatch;
                    continue;
                }
                endpoint = new PhoneLink(host, port, root, null);
                endpoint.request("/link/hello", null, null, null);
            } catch (IOException error) {
                unavailable = error;
                continue;
            }

            JSONObject result = endpoint.request("/link/pair", body, null, null);
            return new JSONObject().put("host", host).put("port", port).put("root", Base64.getEncoder().encodeToString(root))
                    .put("version", result.optString("version")).put("wake", result.optJSONObject("wake"))
                    .put("token", result.getString("token")).put("pcName", result.getString("pcName"));
        }

        if (pinError != null) throw pinError;
        throw new IOException("ПК недоступен. Проверьте локальную сеть и настройки брандмауэра.", unavailable);
    }

    // Older QR codes pin only the root DER hash. This single public GET carries
    // no cookies, code or device credentials. Authenticate the bytes before
    // opening an independent, fully validated TLS connection for pairing.
    private static byte[] fetchPublicRoot(String host, int port) throws Exception {
        javax.net.ssl.X509TrustManager bootstrap = new javax.net.ssl.X509TrustManager() {
            public X509Certificate[] getAcceptedIssuers() { return new X509Certificate[0]; }
            public void checkClientTrusted(X509Certificate[] chain, String type) throws java.security.cert.CertificateException {
                throw new java.security.cert.CertificateException();
            }
            public void checkServerTrusted(X509Certificate[] chain, String type) throws java.security.cert.CertificateException {
                if (chain == null || chain.length == 0) throw new java.security.cert.CertificateException();
                chain[0].checkValidity();
            }
        };
        SSLContext context = SSLContext.getInstance("TLS");
        context.init(null, new javax.net.ssl.TrustManager[]{bootstrap}, null);
        URI uri = new URI("https", null, host, port, "/link/ca.crt", null, null);
        HttpsURLConnection get = (HttpsURLConnection) uri.toURL().openConnection(Proxy.NO_PROXY);
        try {
            get.setSSLSocketFactory(context.getSocketFactory());
            get.setInstanceFollowRedirects(false);
            get.setConnectTimeout(5500);
            get.setReadTimeout(5500);
            get.setUseCaches(false);
            if (get.getResponseCode() != 200) throw new IOException("Нет сертификата ПК.");
            try (InputStream input = get.getInputStream(); ByteArrayOutputStream bytes = new ByteArrayOutputStream()) {
                copy(input, bytes, 16384);
                return bytes.toByteArray();
            }
        } finally { get.disconnect(); }
    }

    static void verifyFingerprint(byte[] root, String fingerprint) throws Exception {
        byte[] hash = MessageDigest.getInstance("SHA-256").digest(root);
        StringBuilder actual = new StringBuilder(64);
        for (byte value : hash) {
            actual.append(Character.forDigit((value & 0xff) >>> 4, 16));
            actual.append(Character.forDigit(value & 0xf, 16));
        }
        if (!fingerprint.contentEquals(actual))
            throw new IOException("Сертификат ПК отличается от указанного в приглашении.");

    }

    static PhoneLink fromSession(JSONObject session) throws Exception {
        return new PhoneLink(session.getString("host"), session.getInt("port"),
                Base64.getDecoder().decode(session.getString("root")), session.getString("token"));
    }

    String gatewayHeaders() throws IOException {
        if (token == null || token.contains("\r") || token.contains("\n")) throw new IOException();
        return "Host: " + base.getAuthority() + "\r\nX-Omni-App: " + VERSION +
                "\r\nX-Omni-Device: " + token + "\r\n";
    }

    javax.net.ssl.SSLSocket connect() throws IOException {
        java.net.Socket transport = new java.net.Socket(Proxy.NO_PROXY);
        try {
            transport.setTcpNoDelay(true);
            transport.connect(new java.net.InetSocketAddress(base.getHost(), base.getPort()), 5500);
            javax.net.ssl.SSLSocket socket = (javax.net.ssl.SSLSocket)
                    tls.createSocket(transport, base.getHost(), base.getPort(), true);
            socket.setSoTimeout(8000);
            javax.net.ssl.SSLParameters options = socket.getSSLParameters();
            options.setEndpointIdentificationAlgorithm("HTTPS");
            socket.setSSLParameters(options);
            socket.startHandshake();
            socket.setSoTimeout(90000);
            return socket;
        } catch (IOException e) {
            transport.close();
            throw e;
        }
    }

    static String wake(JSONArray targets) throws Exception {
        int sent = 0;
        try (java.net.DatagramSocket socket = new java.net.DatagramSocket()) {
            socket.setBroadcast(true);
            for (int i = 0; i < Math.min(targets.length(), 8); i++) {
                String mac = targets.getJSONObject(i).optString("mac").replace("-", "").replace(":", "");
                if (!mac.matches("[0-9A-Fa-f]{12}")) continue;
                byte[] packet = new byte[102];
                java.util.Arrays.fill(packet, 0, 6, (byte)255);
                for (int j = 6; j < packet.length; j++) {
                    int pos = j % 6 * 2;
                    packet[j] = (byte) Integer.parseInt(mac.substring(pos, pos + 2), 16);
                }
                socket.send(new java.net.DatagramPacket(packet, packet.length,
                        java.net.InetAddress.getByName("255.255.255.255"), 9));
                sent++;
            }
        }
        if (sent == 0) throw new IOException("На ПК нет адресов для Wake-on-LAN.");
        return "Запрос отправлен. Через минуту проверьте связь.";
    }

    static final class RemoteRevoked extends IOException {
        RemoteRevoked() { super("Связь с пультом отозвана. Для повторного сопряжения снова нажмите «Пульт ПК»."); }
    }

    String remote(String saved) throws Exception {
        if (saved != null && saved.matches("/r/[A-Za-z0-9_-]{16,64}/")) {
            request(saved + "manifest.webmanifest", null, null, null);
            return saved;
        }
        JSONObject state = request("/api/remote/pair", new JSONObject(), null, null);
        String path = URI.create(state.getJSONObject("pending").getString("url")).getRawPath();
        if (!path.matches("/r/[A-Za-z0-9_-]+/")) throw new IOException("ПК вернул неверную ссылку пульта.");
        return path;
    }

    JSONObject ping() throws Exception {
        return request("/link/ping", null, null, null);
    }

    void upload(String name, InputStream file) throws Exception {
        String query = java.net.URLEncoder.encode(name, "UTF-8");
        request("/link/upload?name=" + query, null, file, "application/octet-stream");
    }

    private JSONObject request(String path, JSONObject body, InputStream file, String mediaType) throws Exception {
        HttpsURLConnection connection = (HttpsURLConnection) base.resolve(path).toURL().openConnection(Proxy.NO_PROXY);
        try {
            connection.setSSLSocketFactory(tls);
            connection.setInstanceFollowRedirects(false);
            connection.setConnectTimeout(5500);
            connection.setReadTimeout(file == null ? 8000 : 60000);
            connection.setRequestProperty("Accept", "application/json");
            connection.setRequestProperty("X-Omni-App", VERSION);
            if (token != null)
                connection.setRequestProperty("X-Omni-Device", token);
            if (body != null || file != null) {
                connection.setRequestMethod("POST");
                connection.setDoOutput(true);
                if (body != null) {
                    byte[] json = body.toString().getBytes(StandardCharsets.UTF_8);
                    connection.setRequestProperty("Content-Type", "application/json");
                    connection.setFixedLengthStreamingMode(json.length);
                    try (OutputStream output = connection.getOutputStream()) {
                        output.write(json);
                    }
                } else {
                    connection.setRequestProperty("Content-Type", mediaType);
                    connection.setChunkedStreamingMode(32 * 1024);
                    try (OutputStream output = connection.getOutputStream()) {
                        copy(file, output, Long.MAX_VALUE);
                    }
                }
            }
            int status = connection.getResponseCode();
            if (status < 200 || status >= 300) {
                if (path.equals("/api/remote/pair")) throw new IOException("Включите «Пульт» в OmniSliv на ПК и повторите.");
                if (status == 403 && path.equals("/link/pair"))
                    throw new IOException("Код уже использован или истёк. Создайте новое приглашение.");
                if (path.startsWith("/r/") && status == 401)
                    throw new RemoteRevoked();
                if (path.startsWith("/r/") && status == 503)
                    throw new IOException("Включите пульт на ПК и повторите.");
                if (status == 401)
                    throw new IOException("ПК больше не узнаёт телефон. Выполните сопряжение заново.");
                throw new IOException("OmniSliv вернул HTTP " + status + ".");
            }
            try (InputStream input = connection.getInputStream(); ByteArrayOutputStream output = new ByteArrayOutputStream()) {
                copy(input, output, MAX_RESPONSE);
                return new JSONObject(output.toString("UTF-8"));
            }
        } finally {
            connection.disconnect();
        }
    }

    private static void copy(InputStream input, OutputStream output, long limit) throws IOException {
        byte[] buffer = new byte[32 * 1024];
        for (int count; (count = input.read(buffer)) != -1; ) {
            limit -= count;
            if (limit < 0)
                throw new IOException("Ответ слишком большой.");
            output.write(buffer, 0, count);
        }
    }

    private static SSLSocketFactory trustOnly(byte[] root) throws Exception {
        CertificateFactory certificates = CertificateFactory.getInstance("X.509");
        X509Certificate authority = (X509Certificate) certificates.generateCertificate(new ByteArrayInputStream(root));
        authority.checkValidity();
        if (authority.getBasicConstraints() < 0)
            throw new IOException("Приглашение не содержит сертификата центра OmniSliv.");
        authority.verify(authority.getPublicKey());
        KeyStore keys = KeyStore.getInstance(KeyStore.getDefaultType());
        keys.load(null);
        keys.setCertificateEntry("omnisliv", authority);
        TrustManagerFactory managers = TrustManagerFactory.getInstance(TrustManagerFactory.getDefaultAlgorithm());
        managers.init(keys);
        SSLContext context = SSLContext.getInstance("TLS");
        context.init(null, managers.getTrustManagers(), null);
        return context.getSocketFactory();
    }

    private static boolean isLanIpv4(String host) {
        if (!host.matches("(?:[0-9]{1,3}\\.){3}[0-9]{1,3}"))
            return false;
        String[] parts = host.split("\\.");
        for (String part : parts) {
            int value = Integer.parseInt(part);
            if (value > 255 || !part.equals(Integer.toString(value)))
                return false;
        }
        int first = Integer.parseInt(parts[0]);
        int second = Integer.parseInt(parts[1]);
        return first == 10 || (first == 192 && second == 168) || (first == 172 && second >= 16 && second <= 31)
                || (first == 169 && second == 254);
    }
}
