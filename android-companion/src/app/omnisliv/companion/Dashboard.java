package app.omnisliv.companion;

import android.Manifest;
import android.app.*;
import android.content.*;
import android.content.pm.PackageManager;
import android.net.Uri;
import android.os.Bundle;
import android.webkit.*;
import org.json.JSONObject;

public final class Dashboard extends Activity {
    private WebView web;
    private Gateway gateway;
    private SharedPreferences prefs;
    private JSONObject session;
    private ValueCallback<Uri[]> selection;
    private PermissionRequest camera;
    private static final int PICK = 7, VIDEO = 8;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        prefs = getSharedPreferences("phone-link", MODE_PRIVATE);
        try {
            session = new JSONObject(prefs.getString("session", ""));
            gateway = new Gateway(PhoneLink.fromSession(session));
        } catch (Exception e) {
            finish();
            return;
        }
        setResult(RESULT_OK);
        web = new WebView(this);
        web.setBackgroundColor(0xff0e1016);
        web.setFitsSystemWindows(true);
        WebSettings settings = web.getSettings();
        settings.setJavaScriptEnabled(true);
        settings.setDomStorageEnabled(true);
        settings.setAllowFileAccess(false);
        settings.setAllowContentAccess(false);
        String remotePath = getIntent().getStringExtra("remote");
        if (remotePath != null) web.setKeepScreenOn(true);
        web.setWebViewClient(new WebViewClient() {
            @Override public boolean shouldOverrideUrlLoading(WebView view, WebResourceRequest r) {
                return !r.isForMainFrame() || !trusted(r.getUrl());
            }
            @Override public WebResourceResponse shouldInterceptRequest(WebView view, WebResourceRequest r) {
                if (trusted(r.getUrl())) {
                    // Main documents must be loaded through the gateway so their
                    // network origin matches the local WebSocket connection.
                    if ("/ui/renderer/js/mobile-phone.js".equals(r.getUrl().getPath())) {
                        try {
                            return new WebResourceResponse("application/javascript", "UTF-8", getAssets().open("mobile-phone.js"));
                        } catch (java.io.IOException ignored) {}
                    }
                    return null;
                }
                return new WebResourceResponse("text/plain", "UTF-8", null);
            }
            @Override public void onReceivedError(WebView v, WebResourceRequest r, WebResourceError error) {
                if (r.isForMainFrame()) failed();
            }
            @Override public void onReceivedHttpError(WebView v, WebResourceRequest r, WebResourceResponse response) {
                if (r.isForMainFrame()) failed();
            }
        });
        web.setWebChromeClient(new WebChromeClient() {
            @Override public boolean onShowFileChooser(WebView v, ValueCallback<Uri[]> cb, FileChooserParams p) {
                if (selection != null) selection.onReceiveValue(null);
                selection = cb;
                Intent i = new Intent(Intent.ACTION_OPEN_DOCUMENT).addCategory(Intent.CATEGORY_OPENABLE)
                        .setType("*/*").putExtra(Intent.EXTRA_ALLOW_MULTIPLE, p.getMode() == FileChooserParams.MODE_OPEN_MULTIPLE);
                String[] types = p.getAcceptTypes();
                if (types.length > 0 && types[0].contains("/")) i.putExtra(Intent.EXTRA_MIME_TYPES, types);
                try { startActivityForResult(i, PICK); }
                catch (ActivityNotFoundException e) { selection = null; cb.onReceiveValue(null); }
                return true;
            }
            @Override public void onPermissionRequest(PermissionRequest r) {
                if (!trusted(r.getOrigin()) || camera != null || !vCamera() ||
                        !java.util.Arrays.asList(r.getResources()).contains(PermissionRequest.RESOURCE_VIDEO_CAPTURE)) {
                    r.deny();
                    return;
                }
                camera = r;
                new AlertDialog.Builder(Dashboard.this).setTitle("Камера для " + session.optString("pcName"))
                    .setMessage("Передавать видео на этот компьютер?")
                    .setNegativeButton("Отмена", (d,w) -> video(false))
                    .setOnCancelListener(d -> video(false))
                    .setPositiveButton("Разрешить", (d,w) -> {
                        if (checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED) video(true);
                        else requestPermissions(new String[]{Manifest.permission.CAMERA}, VIDEO);
                    }).show();
            }
            @Override public void onPermissionRequestCanceled(PermissionRequest r) {
                if (camera == r) camera = null;
            }
        });
        web.addJavascriptInterface(new Bridge(), "OmniNative");
        setContentView(web);
        CookieManager.getInstance().setCookie(gateway.origin, gateway.cookie + "; Path=/; HttpOnly; SameSite=Lax", ok -> {
            if (!isDestroyed() && ok) web.loadUrl(gateway.origin + (remotePath == null ? "/ui/renderer/mobile.html" : remotePath));
            else if (!isDestroyed()) failed();
        });
    }

    private boolean trusted(Uri uri) {
        return ("http://" + uri.getEncodedAuthority()).equals(gateway.origin) && "http".equals(uri.getScheme());
    }

    private boolean vCamera() {
        return web.getUrl() != null && web.getUrl().startsWith(gateway.origin + "/c/");
    }

    private void video(boolean grant) {
        if (camera == null) return;
        if (grant && vCamera()) camera.grant(new String[]{PermissionRequest.RESOURCE_VIDEO_CAPTURE});
        else camera.deny();
        camera = null;
    }

    @Override public void onRequestPermissionsResult(int id, String[] p, int[] results) {
        super.onRequestPermissionsResult(id, p, results);
        if (id == VIDEO) video(results.length > 0 && results[0] == PackageManager.PERMISSION_GRANTED);
    }

    @Override protected void onActivityResult(int id, int code, Intent data) {
        super.onActivityResult(id, code, data);
        if (id != PICK || selection == null) return;
        java.util.List<Uri> picked = new java.util.ArrayList<>();
        if (code == RESULT_OK && data != null) {
            ClipData clip = data.getClipData();
            if (clip != null) {
                for (int i = 0; i < clip.getItemCount(); i++) picked.add(clip.getItemAt(i).getUri());
            } else picked.add(data.getData());
        }
        picked.removeIf(u -> u == null || !"content".equals(u.getScheme()));
        selection.onReceiveValue(picked.isEmpty() ? null : picked.toArray(new Uri[0]));
        selection = null;
    }

    private void failed() {
        if (isFinishing()) return;
        setResult(RESULT_CANCELED);
        finish();
    }

    private volatile boolean clipboardAllowed;
    private boolean clipboardAsked;

    private void askClipboard() {
        if (clipboardAsked || isFinishing()) return;
        clipboardAsked = true;
        new AlertDialog.Builder(this).setTitle("Буфер обмена")
            .setMessage("Разрешить панели ПК читать текст буфера телефона до закрытия панели? После разрешения нажмите «Обновить» или «Отправить на ПК».")
            .setNegativeButton("Отмена", null)
            .setPositiveButton("Разрешить", (d,w) -> clipboardAllowed = true).show();
    }

    final class Bridge {
        @JavascriptInterface public String appVersion() { return PhoneLink.VERSION; }
        @JavascriptInterface public String pcName() { return session.optString("pcName"); }
        @JavascriptInterface public String pcVersion() { return session.optString("version"); }
        @JavascriptInterface public void minimize() { runOnUiThread(Dashboard.this::finish); }
        @JavascriptInterface public void unpair() {
            runOnUiThread(() -> { prefs.edit().clear().apply(); finish(); });
        }
        private boolean allowedPref(String key) {
            return "m-look".equals(key) || "remote-cfg".equals(key) || "remote-scrQ".equals(key);
        }
        @JavascriptInterface public String pref(String key) {
            return allowedPref(key) ? prefs.getString(key, "") : "";
        }
        @JavascriptInterface public void setPref(String key, String value) {
            if (allowedPref(key) && value != null && value.length() < 4096)
                prefs.edit().putString(key, value).apply();
        }
        @JavascriptInterface public String clip() {
            if (!web.hasWindowFocus() || !clipboardAllowed) {
                if (!clipboardAllowed) runOnUiThread(Dashboard.this::askClipboard);
                return "";
            }
            ClipData clip = getSystemService(ClipboardManager.class).getPrimaryClip();
            if (clip == null || clip.getItemCount() == 0 || clip.getItemAt(0).getText() == null) return "";
            return clip.getItemAt(0).getText().toString();
        }
        @JavascriptInterface public void copy(String text) {
            runOnUiThread(() -> getSystemService(ClipboardManager.class).setPrimaryClip(ClipData.newPlainText("OmniSliv", text)));
        }
        @JavascriptInterface public void vibrate(int ms) {
            runOnUiThread(() -> web.performHapticFeedback(android.view.HapticFeedbackConstants.KEYBOARD_TAP));
        }
    }

    @Override public void onBackPressed() {
        if (web.getUrl() != null && web.getUrl().startsWith(gateway.origin + "/ui/"))
            web.evaluateJavascript("if(window.omniBack) window.omniBack(); else OmniNative.minimize()", null);
        else if (web.canGoBack()) web.goBack();
        else finish();
    }

    @Override protected void onPause() {
        if (web != null) web.onPause();
        super.onPause();
    }

    @Override protected void onResume() {
        super.onResume();
        if (web != null) web.onResume();
    }

    @Override protected void onDestroy() {
        if (selection != null) selection.onReceiveValue(null);
        video(false);
        if (gateway != null) {
            CookieManager.getInstance().setCookie(gateway.origin, gateway.cookie + "; Path=/; Max-Age=0; HttpOnly");
            gateway.close();
        }
        if (web != null) web.destroy();
        super.onDestroy();
    }
}
