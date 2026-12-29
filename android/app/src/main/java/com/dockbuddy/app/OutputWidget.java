package com.dockbuddy.app;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.graphics.RectF;
import android.graphics.Typeface;
import android.os.Handler;
import android.os.SystemClock;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;

import org.json.JSONArray;
import org.json.JSONObject;

import java.net.URLEncoder;
import java.util.ArrayList;
import java.util.List;

/**
 * One playback device: its general volume, then system sounds and each program playing on it.
 * Drag a bar to set the level, tap it to mute or unmute.
 */
class OutputWidget extends DeckWidget {
    private static final long POLL_MS = 2000, SEND_EVERY_MS = 150;
    private static final int CARD = 0xFF101631, TRACK = 0xFF26304F, OTHER = 0xFF6B7FA8, MUTE = 0xFF46506B;

    private static class Channel {
        String id, name;
        int level;
        boolean muted;
    }

    private final Handler handler = new Handler();
    private final Card card;
    private final List<Channel> channels = new ArrayList<Channel>();
    private boolean running;
    private int accent = 0xFF22D3EE;
    private String device = "", title = "", deviceName = "";
    private String status = "Conectando…";

    OutputWidget(DeckHost host) {
        super(host);
        card = new Card(host.context());
    }

    @Override public View view() { return card; }

    @Override public void onConfigChanged(Deck.Widget config, int cellPx) {
        super.onConfigChanged(config, cellPx);
        accent = color(0x22D3EE);
        title = option("title", "");
        String chosen = option("device", "");
        if (!chosen.equals(device)) {
            device = chosen;
            deviceName = "";
            status = "Conectando…";
            channels.clear();
        }
        card.invalidate();
        if (running) restart();
    }

    @Override public boolean isBusy() { return card.down >= 0; }

    @Override public void onStart() {
        running = true;
        restart();
    }

    @Override public void onStop() {
        running = false;
        handler.removeCallbacks(poll);
    }

    private void restart() {
        handler.removeCallbacks(poll);
        handler.post(poll);
    }

    private final Runnable poll = new Runnable() {
        @Override public void run() {
            if (!running) return;
            handler.postDelayed(this, POLL_MS);
            if (card.getVisibility() != View.VISIBLE || isBusy()) return; // hidden widgets don't ask the PC
            final String asked = device;
            try {
                host.api().get("/api/output?device=" + URLEncoder.encode(asked, "UTF-8"), new ApiClient.Callback() {
                    @Override public void onResult(JSONObject j, String error) {
                        if (isBusy() || !asked.equals(device)) return;
                        if (error != null) {
                            status = error.contains("404") ? "Salida desconectada" : "Sin conexión con la salida";
                            channels.clear();
                            card.invalidate();
                            return;
                        }
                        read(j);
                    }
                });
            } catch (java.io.UnsupportedEncodingException ignored) { } // UTF-8 always exists
        }
    };

    private void read(JSONObject j) {
        JSONArray arr = j == null ? null : j.optJSONArray("channels");
        if (arr == null) return;
        deviceName = j.optString("device");
        channels.clear();
        for (int i = 0; i < arr.length(); i++) {
            JSONObject o = arr.optJSONObject(i);
            if (o == null) continue;
            Channel c = new Channel();
            c.id = o.optString("id");
            c.name = o.optString("name");
            c.level = o.optInt("volume");
            c.muted = o.optBoolean("muted");
            channels.add(c);
        }
        card.invalidate();
    }

    private void send(Channel c, Integer level, Boolean mute) {
        try {
            JSONObject body = new JSONObject().put("device", device).put("id", c.id);
            if (level != null) body.put("level", level.intValue());
            if (mute != null) body.put("mute", mute.booleanValue());
            host.api().post("/api/output", body, new ApiClient.Callback() {
                @Override public void onResult(JSONObject j, String error) {
                    if (error != null) host.toast(error);
                }
            });
        } catch (Exception e) {
            host.toast(String.valueOf(e.getMessage()));
        }
    }

    /** The chosen title, else the device name without the driver in parentheses. */
    private String heading() {
        if (title.length() > 0) return title;
        String n = deviceName.length() > 0 ? deviceName : device;
        int cut = n.indexOf(" (");
        if (cut > 0) n = n.substring(0, cut);
        return n.length() > 0 ? n : "Salida de audio";
    }

    private class Card extends View {
        private final Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final Paint text = new Paint(Paint.ANTI_ALIAS_FLAG);
        private final RectF rect = new RectF();
        private final RectF bar = new RectF();
        private final float density;
        private final int slop;
        private float left, colW, barTop, barBottom;
        private int count;
        private int down = -1;
        private boolean dragging;
        private float downX, downY;
        private long lastSend;

        Card(Context c) {
            super(c);
            density = c.getResources().getDisplayMetrics().density;
            slop = ViewConfiguration.get(c).getScaledTouchSlop();
        }

        private void measureBars() {
            float pad = Tile.pad(density);
            rect.set(pad, pad, getWidth() - pad, getHeight() - pad);
            float inner = rect.width() - 8 * density;
            count = Math.min(channels.size(), Math.max(1, (int) (inner / (30 * density))));
            colW = count == 0 ? 0 : inner / count;
            left = rect.left + 4 * density;
            barTop = rect.top + 42 * density;
            barBottom = Math.max(barTop + 1, rect.bottom - 22 * density);
        }

        @Override protected void onDraw(Canvas c) {
            measureBars();
            float r = Tile.radius(density);
            paint.setStyle(Paint.Style.FILL);
            paint.setColor(CARD);
            c.drawRoundRect(rect, r, r, paint);
            paint.setStyle(Paint.Style.STROKE);
            paint.setColor((accent & 0x00FFFFFF) | 0x33000000); // soft glow
            paint.setStrokeWidth(4 * density);
            c.drawRoundRect(rect, r, r, paint);
            paint.setColor(accent);
            paint.setStrokeWidth(density);
            c.drawRoundRect(rect, r, r, paint);
            paint.setStyle(Paint.Style.FILL);

            text.setTextAlign(Paint.Align.LEFT);
            text.setTypeface(Typeface.DEFAULT_BOLD);
            text.setTextSize(14 * density);
            text.setColor(accent);
            c.drawText(fit(heading(), rect.width() - 18 * density), rect.left + 9 * density, rect.top + 20 * density, text);

            text.setTypeface(Typeface.DEFAULT);
            text.setTextAlign(Paint.Align.CENTER);
            if (count == 0) {
                text.setColor(Tile.MUTED);
                text.setTextSize(12 * density);
                c.drawText(fit(status, rect.width() - 12 * density), rect.centerX(), rect.centerY() + 8 * density, text);
                return;
            }
            float barW = Math.min(28 * density, colW * 0.6f);
            float corner = 6 * density;
            for (int i = 0; i < count; i++) {
                Channel ch = channels.get(i);
                float x = left + colW * (i + 0.5f);
                bar.set(x - barW / 2, barTop, x + barW / 2, barBottom);
                paint.setColor(TRACK);
                c.drawRoundRect(bar, corner, corner, paint);
                if (ch.level > 0) {
                    bar.top = barBottom - (barBottom - barTop) * ch.level / 100f;
                    paint.setColor(ch.muted ? MUTE : i == 0 ? accent : OTHER);
                    c.drawRoundRect(bar, corner, corner, paint);
                }
                text.setColor(Tile.TEXT);
                text.setTextSize(11 * density);
                c.drawText(ch.muted ? "Mute" : String.valueOf(ch.level), x, barTop - 5 * density, text);
                text.setTextSize(9.5f * density);
                String label = ch.name.length() == 0 ? "?" : Character.toUpperCase(ch.name.charAt(0)) + ch.name.substring(1);
                c.drawText(fit(label, colW - 2 * density), x, barBottom + 14 * density, text);
            }
            if (count > 1) { // line between the general volume and the rest
                paint.setColor(TRACK);
                c.drawRect(left + colW, barTop - 16 * density, left + colW + density, barBottom + 14 * density, paint);
            }
        }

        private String fit(String s, float max) {
            if (text.measureText(s) <= max) return s;
            while (s.length() > 1 && text.measureText(s + "…") > max) s = s.substring(0, s.length() - 1);
            return s + "…";
        }

        private int levelAt(float y) {
            return Math.max(0, Math.min(100, Math.round(100f * (barBottom - y) / (barBottom - barTop))));
        }

        @Override public boolean onTouchEvent(MotionEvent e) {
            measureBars();
            switch (e.getAction()) {
                case MotionEvent.ACTION_DOWN:
                    downX = e.getX();
                    downY = e.getY();
                    dragging = false;
                    int i = count == 0 || downY < barTop - 18 * density ? -1 : (int) Math.floor((downX - left) / colW);
                    down = i >= 0 && i < count ? i : -1;
                    return down >= 0;
                case MotionEvent.ACTION_MOVE:
                    if (down < 0 || down >= channels.size()) return true;
                    if (!dragging && (Math.abs(e.getX() - downX) > slop || Math.abs(e.getY() - downY) > slop)) {
                        dragging = true;
                        if (getParent() != null) getParent().requestDisallowInterceptTouchEvent(true);
                    }
                    if (dragging) {
                        Channel ch = channels.get(down);
                        ch.level = levelAt(e.getY());
                        invalidate();
                        long now = SystemClock.uptimeMillis();
                        if (now - lastSend >= SEND_EVERY_MS) { lastSend = now; send(ch, ch.level, null); }
                    }
                    return true;
                case MotionEvent.ACTION_UP:
                    if (down >= 0 && down < channels.size()) {
                        Channel ch = channels.get(down);
                        if (dragging) {
                            ch.level = levelAt(e.getY());
                            send(ch, ch.level, null);
                        } else {
                            ch.muted = !ch.muted;
                            send(ch, null, ch.muted);
                        }
                        invalidate();
                    }
                    down = -1;
                    return true;
                case MotionEvent.ACTION_CANCEL:
                    down = -1;
                    return true;
            }
            return false;
        }
    }
}
