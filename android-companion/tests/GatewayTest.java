package app.omnisliv.companion;

import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.util.concurrent.*;
import javax.net.ssl.*;

public class GatewayTest {
    static void check(boolean value) { if (!value) throw new AssertionError(); }
    static String read(InputStream in, int count) throws Exception {
        return new String(in.readNBytes(count), StandardCharsets.US_ASCII);
    }
    static void write(Socket s, String text) throws Exception {
        s.getOutputStream().write(text.getBytes(StandardCharsets.US_ASCII));
    }
    public static void main(String[] args) throws Exception {
        var ks = KeyStore.getInstance("PKCS12");
        char[] password = "fixture".toCharArray();
        try (var in = new FileInputStream(args[0])) { ks.load(in, password); }
        byte[] root = ks.getCertificate("fixture").getEncoded();
        String hash = java.util.HexFormat.of().formatHex(java.security.MessageDigest.getInstance("SHA-256").digest(root));
        PhoneLink.verifyFingerprint(root, hash);
        try {
            PhoneLink.verifyFingerprint(root, "0".repeat(64));
            throw new AssertionError("accepted mismatching pin");
        } catch (IOException expected) {}
        var km = KeyManagerFactory.getInstance(KeyManagerFactory.getDefaultAlgorithm());
        km.init(ks, password);
        var ctx = SSLContext.getInstance("TLS");
        ctx.init(km.getKeyManagers(), null, null);
        var addr = InetAddress.getByName("127.0.0.1");
        try (var server = ctx.getServerSocketFactory().createServerSocket(0, 5, addr)) {
            server.setSoTimeout(6000);
            var constructor = PhoneLink.class.getDeclaredConstructors()[0];
            constructor.setAccessible(true);
            var pc = (PhoneLink)constructor.newInstance("192.168.0.2", server.getLocalPort(),
                    ks.getCertificate("fixture").getEncoded(), "test-device");
            // Only the test fixture is allowed to use a loopback PC.
            var base = PhoneLink.class.getDeclaredField("base");
            base.setAccessible(true);
            base.set(pc, URI.create("https://127.0.0.1:" + server.getLocalPort()));
            try (var g = new Gateway(pc)) {
                var uri = URI.create(g.origin);
                String head = " HTTP/1.1\r\nHost: " + uri.getAuthority() + "\r\n";
                try (Socket noCookie = new Socket(addr, uri.getPort())) {
                    noCookie.setSoTimeout(3000);
                    write(noCookie, "GET /" + head + "\r\n");
                    check(noCookie.getInputStream().read() == -1);
                }
                for (boolean ws : new boolean[]{false,true}) {
                    String start = (ws ? "GET /ws" : "POST /link/upload?name=test") + head;
                    var reply = CompletableFuture.runAsync(() -> {
                        try (var upstream = server.accept()) {
                            upstream.setSoTimeout(6000);
                            var input = upstream.getInputStream();
                            StringBuilder headers = new StringBuilder();
                            while (!headers.toString().endsWith("\r\n\r\n")) {
                                int c = input.read();
                                check(c >= 0 && headers.length() < 4096);
                                headers.append((char)c);
                            }
                            String h = headers.toString();
                            check(h.contains("X-Omni-Device: test-device") && !h.contains(g.cookie));
                            if (ws) {
                                check(h.contains("Upgrade: websocket"));
                                write(upstream, "HTTP/1.1 101 Switching Protocols\r\n\r\n");
                            }
                            check(read(input, 4).equals("data"));
                            write(upstream, "done");
                        } catch (Exception e) { throw new RuntimeException(e); }
                    });
                    try (var client = new Socket(addr, uri.getPort())) {
                        client.setSoTimeout(7000);
                        write(client, start + "Cookie: " + g.cookie + "\r\nOrigin: " + g.origin + "\r\n" +
                                (ws ? "Upgrade: websocket\r\n\r\n" : "Content-Length: 4\r\n\r\n"));
                        if (ws) check(read(client.getInputStream(), 36).startsWith("HTTP/1.1 101"));
                        write(client, "data");
                        check(read(client.getInputStream(), 4).equals("done"));
                        reply.get(8, TimeUnit.SECONDS);
                    }
                }
            }
        }
        System.out.println("Gateway OK: cookie, TLS, upload, upgrade, duplex");
    }
}
