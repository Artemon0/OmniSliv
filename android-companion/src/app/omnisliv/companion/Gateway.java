package app.omnisliv.companion;

import java.io.*;
import java.net.*;
import java.nio.charset.StandardCharsets;
import java.util.*;
import java.util.concurrent.*;
import javax.net.ssl.SSLSocket;

// WebView cannot use the per-PC CA for WebSockets. Terminate HTTP only on
// loopback, then use the same authenticated TLS connection as native calls.
final class Gateway implements Closeable {
    private final PhoneLink pc;
    private final ServerSocket listener;
    private final Set<Socket> sockets = ConcurrentHashMap.newKeySet();
    private final ExecutorService workers = Executors.newCachedThreadPool();
    private final String host;
    final String origin;
    final String cookie = "omni_" + UUID.randomUUID() + "=" + UUID.randomUUID();

    Gateway(PhoneLink pc) throws IOException {
        this.pc = pc;
        listener = new ServerSocket(0, 16, InetAddress.getByName("127.0.0.1"));
        host = "127.0.0.1:" + listener.getLocalPort();
        origin = "http://" + host;
        workers.execute(() -> {
            while (!listener.isClosed()) {
                try {
                    Socket local = listener.accept();
                    if (sockets.size() >= 48 || listener.isClosed()) {
                        local.close();
                        continue;
                    }
                    sockets.add(local);
                    workers.execute(() -> serve(local));
                } catch (IOException | RejectedExecutionException stopped) {
                    close();
                }
            }
        });
    }

    private String headers(InputStream input) throws IOException {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        int ending = 0;
        while (ending != 0x0d0a0d0a) {
            int b = input.read();
            if (b < 0 || bytes.size() >= 32768) throw new IOException();
            bytes.write(b);
            ending = (ending << 8) | b;
        }
        String[] lines = bytes.toString("ISO-8859-1").split("\r\n");
        if (!lines[0].matches("(GET|HEAD|POST|PUT|PATCH|DELETE|OPTIONS) /[^\\\\\\s]* HTTP/1\\.1"))
            throw new IOException();
        StringBuilder out = new StringBuilder(lines[0]).append("\r\n");
        boolean allowed = false, validHost = false, ws = false;
        for (int i = 1; i < lines.length; i++) {
            String line = lines[i];
            int colon = line.indexOf(':');
            if (colon < 1 || line.contains("\n") || line.contains("\r")) throw new IOException();
            String key = line.substring(0, colon).toLowerCase(Locale.ROOT);
            String value = line.substring(colon + 1).trim();
            switch (key) {
                case "host": validHost = value.equals(host); break;
                case "cookie": allowed = Arrays.asList(value.split("; *")).contains(cookie); break;
                case "origin": if (!value.equals(origin)) throw new IOException(); break;
                case "connection": case "referer": case "x-omni-device": case "x-omni-app": break;
                case "upgrade": ws = value.equalsIgnoreCase("websocket"); break;
                default: out.append(line).append("\r\n");
            }
        }
        if (!validHost || !allowed) throw new IOException();
        return out.append(pc.gatewayHeaders()).append(ws
                ? "Connection: Upgrade\r\nUpgrade: websocket\r\n\r\n" : "Connection: close\r\n\r\n").toString();
    }

    private static void pump(InputStream input, Socket target) throws IOException {
        OutputStream output = target.getOutputStream();
        byte[] buf = new byte[32768];
        for (int n; (n = input.read(buf)) != -1;) output.write(buf, 0, n);
    }

    private void serve(Socket local) {
        try (Socket client = local) {
            client.setTcpNoDelay(true);
            client.setSoTimeout(10000);
            InputStream input = new BufferedInputStream(client.getInputStream());
            String request = headers(input);
            client.setSoTimeout(0);
            try (SSLSocket upstream = pc.connect()) {
                sockets.add(upstream);
                try {
                    if (listener.isClosed()) return;
                    upstream.getOutputStream().write(request.getBytes(StandardCharsets.ISO_8859_1));
                    workers.execute(() -> {
                        try {
                            pump(input, upstream);
                        } catch (IOException ignored) {
                        } finally {
                            disconnect(upstream);
                        }
                    });
                    pump(upstream.getInputStream(), client);
                } finally {
                    sockets.remove(upstream);
                }
            }
        } catch (IOException | RejectedExecutionException ignored) {
            // WebView reports connection failures and cancels obsolete loads.
        } finally {
            sockets.remove(local);
        }
    }

    private static void disconnect(Closeable c) {
        try { c.close(); } catch (IOException ignored) {}
    }

    public void close() {
        disconnect(listener);
        sockets.forEach(Gateway::disconnect);
        workers.shutdownNow();
    }
}
