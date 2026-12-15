package app.omnisliv.companion;

import android.app.Activity;
import android.content.Intent;
import android.hardware.Camera;
import android.os.Bundle;
import android.os.SystemClock;
import android.view.Surface;
import android.view.SurfaceHolder;
import android.view.SurfaceView;
import android.widget.Button;
import android.widget.LinearLayout;
import android.widget.TextView;

import com.google.zxing.BinaryBitmap;
import com.google.zxing.PlanarYUVLuminanceSource;
import com.google.zxing.ReaderException;
import com.google.zxing.common.HybridBinarizer;
import com.google.zxing.qrcode.QRCodeReader;

import java.io.IOException;

@SuppressWarnings("deprecation")
public final class ScanActivity extends Activity implements SurfaceHolder.Callback {
    static final String INVITATION = "invitation";
    private final QRCodeReader reader = new QRCodeReader();
    private Camera camera;
    private SurfaceHolder surface;
    private TextView status;
    private long lastDecode;
    private boolean done;

    @Override protected void onCreate(Bundle state) {
        super.onCreate(state);
        LinearLayout panel = new LinearLayout(this);
        panel.setOrientation(LinearLayout.VERTICAL);
        panel.setFitsSystemWindows(true);
        panel.setBackgroundColor(0xff0e1016);

        status = new TextView(this);
        status.setText("Наведите камеру на QR-код «OmniSliv для Android»");
        status.setPadding(24, 18, 24, 18);
        panel.addView(status);

        SurfaceView preview = new SurfaceView(this);
        preview.getHolder().addCallback(this);
        panel.addView(preview, new LinearLayout.LayoutParams(-1, 0, 1));

        Button cancel = new Button(this);
        cancel.setText("Отмена");
        cancel.setAllCaps(false);
        cancel.setBackgroundColor(0xff704bea);
        cancel.setOnClickListener(view -> finish());
        panel.addView(cancel);
        setContentView(panel);
    }

    @Override protected void onResume() {
        super.onResume();
        if (surface != null)
            startPreview();
    }

    @Override protected void onPause() {
        stopPreview();
        super.onPause();
    }

    @Override public void surfaceCreated(SurfaceHolder holder) {
        surface = holder;
        startPreview();
    }

    @Override public void surfaceChanged(SurfaceHolder holder, int format, int width, int height) { }

    @Override public void surfaceDestroyed(SurfaceHolder holder) {
        surface = null;
        stopPreview();
    }

    private void startPreview() {
        if (camera != null || done)
            return;
        try {
            int id = backCamera();
            Camera.CameraInfo info = new Camera.CameraInfo();
            Camera.getCameraInfo(id, info);
            camera = Camera.open(id);
            int rotation = getWindowManager().getDefaultDisplay().getRotation();
            int angle = rotation == Surface.ROTATION_90 ? 90 : rotation == Surface.ROTATION_180 ? 180
                    : rotation == Surface.ROTATION_270 ? 270 : 0;
            camera.setDisplayOrientation((info.orientation - angle + 360) % 360);
            camera.setPreviewDisplay(surface);
            Camera.Parameters params = camera.getParameters();
            if (params.getSupportedFocusModes().contains(Camera.Parameters.FOCUS_MODE_CONTINUOUS_PICTURE)) {
                params.setFocusMode(Camera.Parameters.FOCUS_MODE_CONTINUOUS_PICTURE);
                camera.setParameters(params);
            }
            Camera.Size size = camera.getParameters().getPreviewSize();
            camera.setPreviewCallback((pixels, source) -> decode(pixels, size.width, size.height));
            camera.startPreview();
        } catch (RuntimeException | IOException error) {
            stopPreview();
            status.setText("Камера недоступна. Можно вставить приглашение вручную.");
        }
    }

    private static int backCamera() throws IOException {
        Camera.CameraInfo info = new Camera.CameraInfo();
        for (int id = 0; id < Camera.getNumberOfCameras(); id++) {
            Camera.getCameraInfo(id, info);
            if (info.facing == Camera.CameraInfo.CAMERA_FACING_BACK)
                return id;
        }
        throw new IOException("Нет задней камеры.");
    }

    private void decode(byte[] pixels, int width, int height) {
        long now = SystemClock.elapsedRealtime();
        if (done || pixels == null || now - lastDecode < 160)
            return;
        lastDecode = now;
        var source = new PlanarYUVLuminanceSource(pixels, width, height, 0, 0, width, height, false);
        try {
            String text = reader.decode(new BinaryBitmap(new HybridBinarizer(source))).getText();
            if (!PhoneLink.isInvitation(text)) {
                status.setText("Это не приглашение OmniSliv. Наведите камеру на QR-код с ПК.");
                return;
            }
            done = true;
            setResult(RESULT_OK, new Intent().putExtra(INVITATION, text));
            finish();
        } catch (ReaderException ignored) {
            // No complete QR code in this frame.
        }
    }

    private void stopPreview() {
        if (camera == null)
            return;
        Camera active = camera;
        camera = null;
        active.setPreviewCallback(null);
        active.release();
    }
}
