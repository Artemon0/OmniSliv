package app.omnisliv.companion;

import android.Manifest;
import android.app.Activity;
import android.content.pm.PackageManager;
import android.content.Intent;
import android.content.SharedPreferences;
import android.database.Cursor;

import android.net.Uri;
import android.os.Build;
import android.os.Bundle;
import android.provider.OpenableColumns;
import android.text.InputType;
import android.view.View;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

import org.json.JSONObject;

import java.io.IOException;
import java.io.InputStream;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

public final class MainActivity extends Activity {
    private static final int PICK_FILE = 1;
    private static final int SCAN_QR = 2;
    private static final int CAMERA_PERMISSION = 3;
    private final ExecutorService executor = Executors.newSingleThreadExecutor();
    private SharedPreferences preferences;
    private EditText link;
    private Button pair;
    private Button scan;
    private Button ping;
    private Button send;
    private TextView status;
    private boolean busy;

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        preferences = getSharedPreferences("phone-link", MODE_PRIVATE);
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(0xff0e1016);
        scroll.setFitsSystemWindows(true);
        LinearLayout panel = column(scroll);
        panel.setPadding(dp(20), dp(32), dp(20), dp(24));
        TextView title = label(panel, "  OmniSliv", 28, 0xffe6e8ef);
        title.setTypeface(null, android.graphics.Typeface.BOLD);
        title.setCompoundDrawablesWithIntrinsicBounds(getApplicationInfo().icon, 0, 0, 0);
        title.setGravity(android.view.Gravity.CENTER_VERTICAL);
        status = label(panel, "", 14, 0xffbdb0ff);

        connected = card(panel);
        pc = label(connected, "", 22, 0xffffffff);
        label(connected, "Управление ПК, камера, планшет и общий буфер обмена", 14, 0xffa3a9b8);
        open = primary(connected, "Открыть OmniSliv", v -> dashboard());
        remote = addButton(connected, "Пульт ПК", v -> work(() -> {
            String path;
            try {
                path = currentConnection().remote(preferences.getString("remotePath", null));
            } catch (PhoneLink.RemoteRevoked revoked) {
                preferences.edit().remove("remotePath").apply();
                throw revoked;
            }
            preferences.edit().putString("remotePath", path).apply();
            runOnUiThread(() -> {
                if (!isFinishing() && !isDestroyed())
                    startActivityForResult(new Intent(this, Dashboard.class).putExtra("remote", path), 4);
            });
            return "Пульт подключается…";
        }, false));
        wake = addButton(connected, "Включить компьютер", v -> work(() -> {
            JSONObject info = new JSONObject(preferences.getString("session", "")).getJSONObject("wake");
            return PhoneLink.wake(info.getJSONArray("targets"));
        }, false));
        pairing = card(panel);
        label(pairing, "Подключить компьютер", 21, 0xffffffff);
        label(pairing, "Подключитесь к одной сети Wi-Fi. На ПК откройте «Телефон» и создайте QR-код для Android.", 15, 0xffa3a9b8);
        scan = primary(pairing, "Сканировать QR-код", view -> requestScanner());
        scan.setVisibility(getPackageManager().hasSystemFeature(PackageManager.FEATURE_CAMERA_ANY)
                ? View.VISIBLE : View.GONE);
        label(pairing, "Или вставьте приглашение с ПК", 14, 0xffa3a9b8);
        link = new EditText(this);
        link.setHint("omnidesk://link?…");
        link.setTextSize(15);
        link.setPadding(dp(14), dp(12), dp(14), dp(12));
        link.setBackground(shape(0xff11131a, 0xff323849));
        link.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        link.setSingleLine(true);
        link.setSaveEnabled(false);
        pairing.addView(link);
        pair = addButton(pairing, "Подключить", view -> {
            String input = link.getText().toString().trim();
            work(() -> {
                JSONObject session = PhoneLink.pair(input, Build.MODEL, Build.VERSION.RELEASE);
                preferences.edit().remove("remotePath").putString("session", session.toString()).apply();
                return "Подключено к " + session.getString("pcName");
            }, true);
        });
        ping = addButton(connected, "Проверить связь", view -> work(() -> {
            JSONObject response = currentConnection().ping();
            JSONObject saved = new JSONObject(preferences.getString("session", ""));
            for (String key : new String[]{"wake", "pcName", "version"}) if (response.has(key)) saved.put(key, response.get(key));
            preferences.edit().putString("session", saved.toString()).apply();
            return "ПК на связи · " + response.getString("pcName");
        }, false));
        send = addButton(connected, "Отправить файл", view -> {
            Intent picker = new Intent(Intent.ACTION_OPEN_DOCUMENT).setType("*/*");
            picker.addCategory(Intent.CATEGORY_OPENABLE);
            startActivityForResult(picker, PICK_FILE);
        });
        forget = addButton(connected, "Забыть компьютер", v ->
            new android.app.AlertDialog.Builder(this).setTitle("Удалить связь на телефоне?")
                .setMessage("Для повторного подключения понадобится новый QR-код. На ПК устройство можно удалить в разделе «Телефон».")
                .setNegativeButton("Отмена", null).setPositiveButton("Забыть", (dialog, which) -> {
                    preferences.edit().clear().apply();
                    status.setText("Ожидание приглашения");
                    updateButtons();
                }).show());
        forget.setTextColor(0xffff929c);
        setContentView(scroll);
        status.setText(preferences.contains("session") ? "Сохранённый компьютер" : "Связь с компьютером");
        updateButtons();
    }

    private LinearLayout connected, pairing;
    private Button open, wake, forget, remote;
    private TextView pc;

    private int dp(int n) { return Math.round(n * getResources().getDisplayMetrics().density); }

    private android.graphics.drawable.GradientDrawable shape(int color, int edge) {
        android.graphics.drawable.GradientDrawable bg = new android.graphics.drawable.GradientDrawable();
        bg.setColor(color);
        bg.setCornerRadius(dp(14));
        bg.setStroke(dp(1), edge);
        return bg;
    }

    private LinearLayout column(android.view.ViewGroup parent) {
        LinearLayout layout = new LinearLayout(this);
        layout.setOrientation(LinearLayout.VERTICAL);
        parent.addView(layout, -1, -2);
        return layout;
    }

    private LinearLayout card(LinearLayout panel) {
        LinearLayout item = column(panel);
        item.setBackground(shape(0xff171a22, 0xff272c38));
        item.setPadding(dp(16), dp(12), dp(16), dp(18));
        return item;
    }

    private TextView label(LinearLayout panel, String text, int size, int color) {
        TextView label = new TextView(this);
        label.setText(text);
        label.setTextSize(size);
        label.setTextColor(color);
        label.setPadding(0, dp(8), 0, dp(10));
        panel.addView(label);
        return label;
    }

    private Button primary(LinearLayout panel, String text, View.OnClickListener action) {
        Button b = addButton(panel, text, action);
        android.graphics.drawable.GradientDrawable bg = shape(0xff7c5cff, 0x00000000);
        bg.setColors(new int[]{0xff704bea, 0xff386cec});
        bg.setOrientation(android.graphics.drawable.GradientDrawable.Orientation.LEFT_RIGHT);
        b.setBackground(bg);
        return b;
    }

    private Button addButton(LinearLayout panel, String label, View.OnClickListener click) {
        Button button = new Button(this);
        button.setText(label);
        button.setTextSize(16);
        button.setAllCaps(false);
        button.setBackground(shape(0xff242936, 0xff323849));
        button.setOnClickListener(click);
        LinearLayout.LayoutParams params = new LinearLayout.LayoutParams(-1, -2);
        params.topMargin = dp(10);
        button.setMinHeight(dp(50));
        panel.addView(button, params);
        return button;
    }

    private void dashboard() {
        startActivityForResult(new Intent(this, Dashboard.class), 4);
    }
    private PhoneLink currentConnection() throws Exception {
        String session = preferences.getString("session", null);
        if (session == null)
            throw new IOException("Сначала выполните сопряжение.");
        return PhoneLink.fromSession(new JSONObject(session));
    }

    private void updateButtons() {
        boolean ready = !busy && preferences.contains("session");
        boolean saved = preferences.contains("session");
        connected.setVisibility(saved ? View.VISIBLE : View.GONE);
        pairing.setVisibility(saved ? View.GONE : View.VISIBLE);
        if (saved) {
            try {
                JSONObject session = new JSONObject(preferences.getString("session", ""));
                pc.setText(session.optString("pcName"));
                JSONObject info = session.optJSONObject("wake");
                wake.setVisibility(info != null && info.optJSONArray("targets") != null &&
                        info.optJSONArray("targets").length() > 0 ? View.VISIBLE : View.GONE);
            } catch (org.json.JSONException e) { status.setText("Повторите сопряжение"); }
        }
        open.setEnabled(ready);
        remote.setEnabled(ready);
        wake.setEnabled(ready);
        forget.setEnabled(!busy);
        link.setEnabled(!busy);
        pair.setEnabled(!busy);
        scan.setEnabled(!busy);
        ping.setEnabled(ready);
        send.setEnabled(ready);
    }

    private interface Operation {
        String run() throws Exception;
    }

    private void work(Operation operation, boolean clearLink) {
        if (busy)
            return;
        busy = true;
        status.setText("Выполняется…");
        updateButtons();
        executor.execute(() -> {
            String message;
            boolean success = false;
            try {
                message = operation.run();
                success = true;
            } catch (Exception error) {
                message = error instanceof IOException && error.getMessage() != null
                        ? error.getMessage() : "Не удалось выполнить запрос. Проверьте приглашение и соединение.";
            }
            String result = message;
            boolean reset = clearLink && success;
            runOnUiThread(() -> {
                if (isDestroyed())
                    return;
                busy = false;
                status.setText(result);
                if (reset)
                    link.setText("");
                if (reset) dashboard();
                updateButtons();
            });
        });
    }

    private void requestScanner() {
        if (checkSelfPermission(Manifest.permission.CAMERA) == PackageManager.PERMISSION_GRANTED)
            openScanner();
        else
            requestPermissions(new String[]{Manifest.permission.CAMERA}, CAMERA_PERMISSION);
    }

    private void openScanner() {
        startActivityForResult(new Intent(this, ScanActivity.class), SCAN_QR);
    }

    @Override public void onRequestPermissionsResult(int request, String[] permissions, int[] results) {
        super.onRequestPermissionsResult(request, permissions, results);
        if (request != CAMERA_PERMISSION)
            return;
        if (results.length > 0 && results[0] == PackageManager.PERMISSION_GRANTED)
            openScanner();
        else
            status.setText("Доступ к камере не предоставлен. Приглашение можно вставить вручную.");
    }

    @Override protected void onActivityResult(int requestCode, int resultCode, Intent result) {
        super.onActivityResult(requestCode, resultCode, result);
        if (requestCode == 4) {
            updateButtons();
            status.setText(!preferences.contains("session") ? "Связь удалена" : resultCode == RESULT_OK
                    ? "Сохранённый компьютер" : "Панель недоступна. Проверьте связь и запуск OmniSliv на ПК.");
            return;
        }
        if (resultCode != RESULT_OK || result == null)
            return;
        if (requestCode == SCAN_QR) {
            link.setText(result.getStringExtra(ScanActivity.INVITATION));
            status.setText("Приглашение считано. Нажмите «Подключить».");
            return;
        }
        if (requestCode != PICK_FILE || result.getData() == null)
            return;
        Uri uri = result.getData();
        work(() -> {
            String name = "файл";
            try (Cursor cursor = getContentResolver().query(uri, new String[]{OpenableColumns.DISPLAY_NAME}, null, null, null)) {
                if (cursor != null && cursor.moveToFirst() && !cursor.isNull(0))
                    name = cursor.getString(0);
            }
            try (InputStream file = getContentResolver().openInputStream(uri)) {
                if (file == null)
                    throw new IOException("Файл не удалось прочитать.");
                currentConnection().upload(name, file);
            }
            return "Отправлено · " + name;
        }, false);
    }

    @Override protected void onDestroy() {
        executor.shutdown();
        super.onDestroy();
    }
}
