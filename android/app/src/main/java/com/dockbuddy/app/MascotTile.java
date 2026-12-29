package com.dockbuddy.app;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.RectF;
import android.os.Handler;
import android.os.SystemClock;
import android.view.View;

import java.util.Random;

/**
 * A small cube with a face. The eyes wander, blink, follow the finger, and the face winks when
 * tapped and squints happily when {@link #cheer()} is called.
 */
public class MascotTile extends View {
    private static final long FRAME_MS = 40;

    private final Handler handler = new Handler();
    private final Random random = new Random();
    private final Paint bg = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint white = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint dark = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint line = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final RectF rect = new RectF();
    private final RectF arc = new RectF();
    private final float density;

    private float lookX, lookY, targetX, targetY; // -1..1, where the pupils are looking
    private boolean blinking;
    private long blinkEnd, nextBlink, nextWander, cheerUntil, winkUntil;
    private boolean running;
    private boolean holding; // a finger is down: keep looking at it instead of wandering

    public MascotTile(Context c) {
        super(c);
        density = c.getResources().getDisplayMetrics().density;
        bg.setColor(0xFF26A69A);
        white.setColor(0xFFFFFFFF);
        dark.setColor(0xFF102027);
        line.setColor(0xFF102027);
        line.setStyle(Paint.Style.STROKE);
        line.setStrokeCap(Paint.Cap.ROUND);
        setOnClickListener(new OnClickListener() {
            @Override public void onClick(View v) {
                winkUntil = SystemClock.uptimeMillis() + 500;
                invalidate();
            }
        });
    }

    public void setColor(int color) {
        bg.setColor(color);
        invalidate();
    }

    public void start() {
        if (running) return;
        running = true;
        long now = SystemClock.uptimeMillis();
        nextBlink = now + 2000;
        nextWander = now + 800;
        handler.post(tick);
    }

    public void stop() {
        running = false;
        handler.removeCallbacks(tick);
    }

    /** Happy squint for a moment, e.g. after a button ran successfully. */
    public void cheer() {
        cheerUntil = SystemClock.uptimeMillis() + 900;
        invalidate();
    }

    /** Looks toward a point in screen coordinates and pauses wandering for a while. */
    public void lookAt(float rawX, float rawY) {
        int[] loc = new int[2];
        getLocationOnScreen(loc);
        float dx = rawX - (loc[0] + getWidth() / 2f), dy = rawY - (loc[1] + getHeight() / 2f);
        float len = (float) Math.sqrt(dx * dx + dy * dy);
        if (len < 1f) {
            targetX = 0;
            targetY = 0;
        } else {
            float strength = Math.min(1f, len / (getWidth() * 1.5f));
            targetX = dx / len * strength;
            targetY = dy / len * strength;
        }
        holding = true;
    }

    /** The finger lifted: keep the last gaze for a moment, then resume wandering. */
    public void release() {
        holding = false;
        nextWander = SystemClock.uptimeMillis() + 2500;
    }

    private final Runnable tick = new Runnable() {
        @Override public void run() {
            if (!running) return;
            long now = SystemClock.uptimeMillis();
            if (!holding && now >= nextWander) {
                if (random.nextInt(10) < 3) {
                    targetX = 0;
                    targetY = 0;
                } else {
                    double angle = random.nextDouble() * Math.PI * 2;
                    float radius = 0.45f + random.nextFloat() * 0.55f;
                    targetX = (float) Math.cos(angle) * radius;
                    targetY = (float) Math.sin(angle) * radius;
                }
                nextWander = now + 1200 + random.nextInt(2600);
            }
            if (!blinking && now >= nextBlink) {
                blinking = true;
                blinkEnd = now + 140;
                nextBlink = now + 2500 + random.nextInt(3500);
            } else if (blinking && now >= blinkEnd) {
                blinking = false;
            }
            lookX += (targetX - lookX) * 0.35f;
            lookY += (targetY - lookY) * 0.35f;
            invalidate();
            handler.postDelayed(this, FRAME_MS);
        }
    };

    @Override protected void onAttachedToWindow() {
        super.onAttachedToWindow();
        start();
    }

    @Override protected void onDetachedFromWindow() {
        stop();
        super.onDetachedFromWindow();
    }

    // Personaje anime original. Coordenadas en centésimas del botón, desde su centro.
    private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final android.graphics.Path path = new android.graphics.Path();
    private float cx, cy, u;

    private void oval(Canvas c, int color, float x, float y, float rx, float ry) {
        paint.setColor(color);
        arc.set(cx + (x - rx) * u, cy + (y - ry) * u, cx + (x + rx) * u, cy + (y + ry) * u);
        c.drawOval(arc, paint);
    }

    /** Filled shape: a start point followed by groups of (control x, control y, x, y). */
    private void shape(Canvas c, int color, float... p) {
        path.reset();
        path.moveTo(cx + p[0] * u, cy + p[1] * u);
        for (int i = 2; i + 3 < p.length; i += 4)
            path.quadTo(cx + p[i] * u, cy + p[i + 1] * u, cx + p[i + 2] * u, cy + p[i + 3] * u);
        path.close();
        paint.setColor(color);
        c.drawPath(path, paint);
    }

    @Override protected void onDraw(Canvas c) {
        float pad = Tile.pad(density), r = Tile.radius(density);
        rect.set(pad, pad, getWidth() - pad, getHeight() - pad);
        c.drawRoundRect(rect, r, r, bg);
        u = Math.min(rect.width(), rect.height()) / 100f;
        cx = rect.centerX();
        cy = rect.centerY();
        long now = SystemClock.uptimeMillis();
        boolean cheering = now < cheerUntil, winking = now < winkUntil;
        int hair = 0xFF22D3EE, shade = 0xFF0E7490, skin = 0xFFFFE0CC, ink = 0xFF1E1B4B;

        shape(c, shade, -36, 24, -46, -44, 0, -45, 46, -44, 36, 24, 0, 40, -36, 24);
        oval(c, skin, 0, 5, 30, 31);
        // flequillo en puntas
        shape(c, hair, -33, 6, -42, -42, 0, -43, 42, -42, 33, 6, 27, -8, 21, -10,
                15, -6, 12, -2, 7, -14, 2, -18, -5, -4, -10, -2, -11, -12, -16, -17, -24, -4, -33, 6);
        // auriculares
        oval(c, 0xFFE879F9, -34, 6, 6, 11);
        oval(c, 0xFFE879F9, 34, 6, 6, 11);

        line.setColor(ink);
        line.setStrokeWidth(3 * u);
        for (int side = -1; side <= 1; side += 2) {
            float x = side * 13;
            if (cheering || blinking || (winking && side == 1)) {
                arc.set(cx + (x - 8) * u, cy + 4 * u, cx + (x + 8) * u, cy + 16 * u);
                c.drawArc(arc, cheering ? 200 : 20, 140, false, line);
            } else {
                float px = x + lookX * 2.5f, py = 9 + lookY * 2.5f;
                oval(c, 0xFFFFFFFF, x, 8, 8.5f, 11);
                oval(c, 0xFF7C3AED, px, py, 6, 8.5f);
                oval(c, ink, px, py + 1, 3, 4.5f);
                oval(c, 0xFFFFFFFF, px - 2, py - 3.5f, 2.2f, 2.8f);
                arc.set(cx + (x - 9) * u, cy - 4 * u, cx + (x + 9) * u, cy + 14 * u);
                c.drawArc(arc, 210, 120, false, line);
            }
        }
        oval(c, 0x66FB7185, -20, 21, 6, 3);
        oval(c, 0x66FB7185, 20, 21, 6, 3);
        if (cheering) oval(c, 0xFFBE123C, 0, 26, 5, 5);
        else {
            line.setStrokeWidth(2 * u);
            arc.set(cx - 5 * u, cy + 20 * u, cx + 5 * u, cy + 27 * u);
            c.drawArc(arc, 20, 140, false, line);
        }
    }
}
