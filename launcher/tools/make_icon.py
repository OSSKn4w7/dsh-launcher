#!/usr/bin/env python3
"""DSH Launcher icon generator (Pillow + NumPy, code-drawn, original design).

Run:  py -3.12 launcher/tools/make_icon.py
Outputs (relative to project root):
  launcher/src/DSHLauncher/Assets/app.ico          (7 layers, 32bpp DIB + PNG 256)
  launcher/src/DSHLauncher/Assets/app-preview.png  (256x256 RGBA)

Design (enriched layer stack, guided by the icon-design / draw-icons skills):
  - outer dark rim + 135 deg blue gradient hexagon with top-left bevel light and
    bottom-right bevel shadow, outer outline #0B3A7A, soft drop shadow
  - mid bevel ring (86% radius) with recessed dark stroke, top-left rim highlight
    and 6 subtle panel ticks (>=128 only)
  - darker inner core (72%) with gradient, inner highlight/shadow bands, inner glow,
    two-layer diagonal gloss
  - white bold "DSH" (>=64px) or "D>" (<=48px, terminal prompt hint), text shadow >=64
  - 16px: solid core, 92% span, thickened D> for pixel clarity
All sizes are rendered independently on 4x/8x supersampled canvases and downsampled
with premultiplied-alpha LANCZOS.
"""
from __future__ import annotations

import math
import os
from PIL import Image, ImageDraw, ImageFilter, ImageFont
import numpy as np

_SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
_PROJECT_ROOT = os.path.dirname(os.path.dirname(_SCRIPT_DIR))
OUT_DIR = os.path.join(_PROJECT_ROOT, "launcher", "src", "DSHLauncher", "Assets")
ICO_PATH = os.path.join(OUT_DIR, "app.ico")
PNG_PATH = os.path.join(OUT_DIR, "app-preview.png")

SIZES = [16, 24, 32, 48, 64, 128, 256]
EXPECT_SIZES = [(s, s) for s in SIZES]

# ---- exact palette from the spec ----
OUTER_STOPS = [(0.0, (0x48, 0x90, 0xF5)), (0.5, (0x13, 0x70, 0xF3)), (1.0, (0x0B, 0x5B, 0xCB))]
RING_STOPS = [(0.0, (0x2F, 0x82, 0xF3)), (1.0, (0x0A, 0x4E, 0xB8))]
INNER_STOPS = [(0.0, (0x0F, 0x5F, 0xC0)), (1.0, (0x0A, 0x4E, 0xA8))]
OUTLINE = (0x0B, 0x3A, 0x7A)
RECESS = (0x06, 0x2C, 0x66)
SHADOW = (0x07, 0x2A, 0x5C)
HL = (0x6F, 0xA8, 0xFF)
RIM_LIGHT = (0xBF, 0xD9, 0xFF)
WHITE = (255, 255, 255)

FONT_DIR = r"C:\Windows\Fonts"
FONT_PRIMARY = os.path.join(FONT_DIR, "segoeuib.ttf")
FONT_NARROW = os.path.join(FONT_DIR, "bahnschrift.ttf")
FONT_FALLBACK = os.path.join(FONT_DIR, "arialbd.ttf")


# ---------------- geometry ----------------
def rounded_hex_points(cx, cy, R, rc):
    """Vertex-top regular hexagon with rounded corners."""
    verts = []
    for i in range(6):
        a = math.radians(-90 + 60 * i)
        verts.append((cx + R * math.cos(a), cy + R * math.sin(a)))
    pts = []
    half_angle = math.radians(60)
    for i in range(6):
        p_prev = verts[(i - 1) % 6]
        p = verts[i]
        p_next = verts[(i + 1) % 6]
        v1 = (p_prev[0] - p[0], p_prev[1] - p[1])
        v2 = (p_next[0] - p[0], p_next[1] - p[1])
        l1 = math.hypot(*v1)
        l2 = math.hypot(*v2)
        u1 = (v1[0] / l1, v1[1] / l1)
        u2 = (v2[0] / l2, v2[1] / l2)
        t = rc / math.tan(half_angle)
        a = (p[0] + u1[0] * t, p[1] + u1[1] * t)
        b = (p[0] + u2[0] * t, p[1] + u2[1] * t)
        bis = (u1[0] + u2[0], u1[1] + u2[1])
        bl = math.hypot(*bis)
        bis = (bis[0] / bl, bis[1] / bl)
        dist = rc / math.sin(half_angle)
        center = (p[0] + bis[0] * dist, p[1] + bis[1] * dist)
        ang_a = math.atan2(a[1] - center[1], a[0] - center[0])
        ang_b = math.atan2(b[1] - center[1], b[0] - center[0])
        delta = (ang_b - ang_a + math.pi) % (2 * math.pi) - math.pi
        n = max(6, int(abs(delta) / (math.pi / 36)))
        for k in range(n + 1):
            ang = ang_a + delta * k / n
            pts.append((center[0] + rc * math.cos(ang), center[1] + rc * math.sin(ang)))
    return pts


# ---------------- image helpers ----------------
def gradient_array(W, stops):
    y, x = np.mgrid[0:W, 0:W].astype(np.float32)
    t = (x + y) / (2.0 * (W - 1))
    out = np.zeros((W, W, 3), np.float32)
    for c in range(3):
        vals = np.zeros_like(t)
        for i in range(len(stops) - 1):
            t0, c0 = stops[i]
            t1, c1 = stops[i + 1]
            seg = (t >= t0) & (t <= t1)
            k = (t - t0) / max(1e-6, (t1 - t0))
            vals = np.where(seg, c0[c] + (c1[c] - c0[c]) * np.clip(k, 0, 1), vals)
        out[..., c] = vals
    return out


def mask_from_draw(W, fn):
    m = Image.new("L", (W, W), 0)
    d = ImageDraw.Draw(m)
    fn(d)
    return np.asarray(m).astype(np.float32) / 255.0


def blur_mask(mask_arr, radius):
    if radius <= 0:
        return mask_arr
    im = Image.fromarray(np.clip(mask_arr * 255.0, 0, 255).astype(np.uint8), "L")
    im = im.filter(ImageFilter.GaussianBlur(radius))
    return np.asarray(im).astype(np.float32) / 255.0


def shift_mask(mask, dx, dy):
    out = np.zeros_like(mask)
    h, w = mask.shape
    ys0 = max(0, -dy)
    ys1 = min(h, h - dy)
    xs0 = max(0, -dx)
    xs1 = min(w, w - dx)
    if ys0 < ys1 and xs0 < xs1:
        out[ys0 + dy:ys1 + dy, xs0 + dx:xs1 + dx] = mask[ys0:ys1, xs0:xs1]
    return out


def over(dst, src_rgb, src_a):
    """Straight-alpha 'source over' compositing in float. dst: HxWx4."""
    da = dst[..., 3:4] / 255.0
    sa = src_a[..., None] if src_a.ndim == 2 else src_a
    out_a = sa + da * (1.0 - sa)
    safe = np.where(out_a > 1e-6, out_a, 1.0)
    rgb = src_rgb if src_rgb.ndim == 3 else np.broadcast_to(np.asarray(src_rgb, np.float32), dst[..., :3].shape)
    dst[..., :3] = np.where(out_a > 1e-6, (rgb * sa + dst[..., :3] * da * (1.0 - sa)) / safe, dst[..., :3])
    dst[..., 3:4] = out_a * 255.0
    return dst


def downsample_premultiplied(rgba_float, factor, target):
    rgb = rgba_float[..., :3].astype(np.float32)
    a = rgba_float[..., 3].astype(np.float32) / 255.0
    prem = rgb * a[..., None]
    chans = []
    for c in range(3):
        im = Image.fromarray(prem[..., c], mode="F").resize((target, target), Image.Resampling.LANCZOS)
        chans.append(np.asarray(im, dtype=np.float32))
    im_a = Image.fromarray(a, mode="F").resize((target, target), Image.Resampling.LANCZOS)
    out_a = np.clip(np.asarray(im_a, dtype=np.float32), 0.0, 1.0)
    out_rgb = np.zeros((target, target, 3), np.float32)
    for c in range(3):
        cand = np.where(out_a > 1e-4, chans[c] / np.maximum(out_a, 1e-4), 0.0)
        out_rgb[..., c] = np.clip(cand, 0.0, 255.0)
    out = np.zeros((target, target, 4), np.float32)
    out[..., :3] = out_rgb
    out[..., 3] = out_a * 255.0
    return np.clip(out, 0, 255).astype(np.uint8)


# ---------------- fonts / text ----------------
def load_font(path, size, variation=None):
    try:
        f = ImageFont.truetype(path, size)
        if variation:
            try:
                f.set_variation_by_name(variation)
            except Exception:
                pass
        return f
    except Exception:
        try:
            return ImageFont.truetype(FONT_FALLBACK, size)
        except Exception:
            return ImageFont.load_default(size)


def layout_metrics(draw, label, font, tracking):
    boxes = []
    widths = []
    for ch in label:
        bb = draw.textbbox((0, 0), ch, font=font, anchor="ls")
        boxes.append(bb)
        widths.append(bb[2] - bb[0])
    total = sum(widths) + tracking * (len(label) - 1)
    min_y = min(b[1] for b in boxes)
    max_y = max(b[3] for b in boxes)
    return boxes, widths, total, min_y, max_y


def fit_font(label, max_w, max_h, tracking_ratio, font_path, variation=None):
    probe = ImageDraw.Draw(Image.new("L", (8, 8), 0))
    lo, hi = 4, 4000
    best = None
    while lo <= hi:
        mid = (lo + hi) // 2
        f = load_font(font_path, mid, variation)
        track = tracking_ratio * mid
        boxes, widths, total, min_y, max_y = layout_metrics(probe, label, f, track)
        if total <= max_w and (max_y - min_y) <= max_h:
            best = (mid, f, track)
            lo = mid + 1
        else:
            hi = mid - 1
    if best is None:
        f = load_font(font_path, 8, variation)
        best = (8, f, tracking_ratio * 8)
    return best


def draw_label_mask(W, cx, cy, label, font, tracking, stroke_width=0):
    m = Image.new("L", (W, W), 0)
    d = ImageDraw.Draw(m)
    boxes, widths, total, min_y, max_y = layout_metrics(d, label, font, tracking)
    x = cx - total / 2.0
    baseline = cy - (min_y + max_y) / 2.0
    for ch, bb, w in zip(label, boxes, widths):
        if stroke_width > 0:
            d.text((x - bb[0], baseline), ch, font=font, fill=255, anchor="ls", stroke_width=stroke_width, stroke_fill=255)
        else:
            d.text((x - bb[0], baseline), ch, font=font, fill=255, anchor="ls")
        x += w + tracking
    return np.asarray(m).astype(np.float32) / 255.0


def rounded_rect_points(cx, cy, half_len, half_wid, angle):
    ca, sa = math.cos(angle), math.sin(angle)
    pts = []
    for dy in (-half_wid, half_wid):
        for dx in (-half_len, half_len):
            pts.append((cx + dx * ca - dy * sa, cy + dx * sa + dy * ca))
    return [pts[0], pts[1], pts[2], pts[3]]


# ---------------- render one size ----------------
def render_size(S):
    SS = 8 if S <= 32 else 4
    W = S * SS
    cx = cy = W / 2.0
    R = 0.46 * W if S == 16 else 0.43 * W
    rc = 0.08 * R
    R_in = 0.72 * R
    R_ring = 0.86 * R
    rc_in = 0.08 * R_in
    rc_ring = 0.08 * R_ring

    outer_pts = rounded_hex_points(cx, cy, R, rc)
    ring_pts = rounded_hex_points(cx, cy, R_ring, rc_ring)
    inner_pts = rounded_hex_points(cx, cy, R_in, rc_in)

    yy, xx = np.mgrid[0:W, 0:W].astype(np.float32)
    rgba = np.zeros((W, W, 4), np.float32)

    outer_fill = mask_from_draw(W, lambda d: d.polygon(outer_pts, fill=255))
    inner_fill = mask_from_draw(W, lambda d: d.polygon(inner_pts, fill=255))

    # --- 1. outer drop shadow (skip <= 32) ---
    if S > 32:
        dy = int(round(0.015 * W))
        sigma = 0.025 * W
        sm = np.zeros_like(outer_fill)
        if dy >= 0:
            sm[dy:, :] = outer_fill[:W - dy, :]
        else:
            sm[:W + dy, :] = outer_fill[-dy:, :]
        sm = blur_mask(sm, sigma) * 0.40
        over(rgba, np.array(SHADOW, np.float32), sm)

    # --- 2. outer hexagon gradient ---
    over(rgba, gradient_array(W, OUTER_STOPS), outer_fill)

    # bevel rim inside outer hexagon: top-left light, bottom-right dark
    if S >= 48:
        hw_bevel = max(1, int(round(0.012 * W)))
        b_right = outer_fill * (1.0 - shift_mask(outer_fill, -hw_bevel, -hw_bevel))
        b_left = outer_fill * (1.0 - shift_mask(outer_fill, hw_bevel, hw_bevel))
        over(rgba, np.array(SHADOW, np.float32), b_right * 0.45)
        over(rgba, np.array(RIM_LIGHT, np.float32), b_left * 0.30)

    # --- 3. outer outline (0.8% edge, min 1 target pixel) ---
    ow = max(SS, int(round(0.008 * S * SS)))
    outline_mask = mask_from_draw(
        W, lambda d: d.line(outer_pts + [outer_pts[0]], fill=255, width=ow, joint="curve")
    )
    over(rgba, np.array(OUTLINE, np.float32), outline_mask)

    # --- 4. mid bevel ring (>=64): darker frame + recess + rim light + ticks (>=128) ---
    if S >= 64:
        ring_fill = mask_from_draw(W, lambda d: d.polygon(ring_pts, fill=255)) * (1.0 - inner_fill)
        ring_rgba = np.zeros((W, W, 4), np.float32)
        ring_rgba[..., :3] = gradient_array(W, RING_STOPS)
        ring_rgba[..., 3] = ring_fill * 255.0
        # top-left lit arc on the ring's outer edge, bottom-right in shade
        rg_hw = max(1, int(round(0.006 * W)))
        ring_light = ring_fill * (1.0 - shift_mask(ring_fill, rg_hw, rg_hw))
        ring_shade = ring_fill * (1.0 - shift_mask(ring_fill, -rg_hw, -rg_hw))
        over(ring_rgba, np.array(RIM_LIGHT, np.float32), ring_light * 0.38)
        over(ring_rgba, np.array(SHADOW, np.float32), ring_shade * 0.35)
        over(rgba, ring_rgba[..., :3], ring_rgba[..., 3] / 255.0)

        # recessed stroke around the inner core
        ow_rec = max(SS, int(round(0.006 * S * SS)))
        rec_mask = mask_from_draw(
            W, lambda d: d.line(inner_pts + [inner_pts[0]], fill=255, width=ow_rec, joint="curve")
        ) * (1.0 - inner_fill * 0.0)
        over(rgba, np.array(RECESS, np.float32), rec_mask * 0.55)

        # 6 subtle panel ticks on the ring (256/128 only)
        if S >= 128:
            tick_w = max(1.0, 0.010 * W)
            tick_len = max(2.0, 0.18 * (R_ring - R_in))
            mid_r = (R_ring + R_in) / 2.0
            ticks = np.zeros((W, W), np.float32)
            ti = Image.new("L", (W, W), 0)
            td = ImageDraw.Draw(ti)
            for k in range(6):
                ang = math.radians(-90 + 60 * k)
                tx = cx + mid_r * math.cos(ang)
                ty = cy + mid_r * math.sin(ang)
                td.polygon(rounded_rect_points(tx, ty, tick_len, tick_w, ang), fill=255)
            ticks = np.asarray(ti).astype(np.float32) / 255.0 * ring_fill
            over(rgba, np.array(WHITE, np.float32), ticks * 0.30)

    # --- 5. inner core ---
    if S == 16:
        inner_rgb = np.zeros((W, W, 3), np.float32)
        inner_rgb[...] = np.array(INNER_STOPS[1][1], np.float32)
        over(rgba, inner_rgb, inner_fill)
    else:
        inner_rgb = gradient_array(W, INNER_STOPS)
        hw = max(1, int(round(0.004 * S * SS)))
        top_left_band = inner_fill * (1.0 - shift_mask(inner_fill, hw, hw))
        bottom_right_band = inner_fill * (1.0 - shift_mask(inner_fill, -hw, -hw))
        inner_rgba = np.zeros((W, W, 4), np.float32)
        inner_rgba[..., :3] = inner_rgb
        inner_rgba[..., 3] = inner_fill * 255.0
        # soft inner glow behind the lettering (>=64)
        if S >= 64:
            gx = (xx - cx) / (0.23 * W)
            gy = (yy - (cy - 0.015 * W)) / (0.17 * W)
            glow = np.clip(1.0 - np.sqrt(gx * gx + gy * gy), 0.0, 1.0)
            glow = (glow * glow) * inner_fill * 0.10
            over(inner_rgba, np.array(WHITE, np.float32), glow)
        over(inner_rgba, np.array(HL, np.float32), top_left_band * 0.50)
        over(inner_rgba, np.array(SHADOW, np.float32), bottom_right_band * 0.40)
        over(rgba, inner_rgba[..., :3], inner_rgba[..., 3] / 255.0)

    # --- 6. diagonal gloss (skip <= 32): wide soft band + thin secondary streak ---
    if S > 32:
        theta = math.radians(30.0)
        feather = 0.012 * W
        f = (yy - cy) - math.tan(theta) * (xx - cx)
        w = np.clip(0.5 - f / (2.0 * feather), 0.0, 1.0)
        w = w * w * (3.0 - 2.0 * w)
        over(rgba, np.array(WHITE, np.float32), 0.20 * w * inner_fill)
        if S >= 64:
            # thin specular streak parallel to the main path, offset down-right
            f2 = f - 0.085 * W
            w2 = np.clip(1.0 - np.abs(f2) / (0.014 * W), 0.0, 1.0)
            w2 = w2 * w2
            over(rgba, np.array(WHITE, np.float32), 0.11 * w2 * inner_fill)

    # --- 7. label ---
    label = "DSH" if S >= 64 else "D>"
    inner_width = math.sqrt(3.0) * R_in
    if label == "DSH":
        max_w = inner_width * 0.80
        max_h = R_in * 1.15
        tracking_ratio = 0.04
    else:
        max_w = inner_width * (0.95 if S == 16 else 0.86)
        max_h = R_in * (1.45 if S == 16 else 1.30)
        tracking_ratio = 0.08
    fs, font, track = fit_font(label, max_w, max_h, tracking_ratio, FONT_PRIMARY, None)
    stroke_w = max(1, int(round(fs * 0.045))) if S <= 16 else 0
    text_mask = draw_label_mask(W, cx, cy, label, font, track, stroke_w)
    if S >= 64:
        off = max(1, int(round(0.004 * S * SS)))
        shadow_mask = shift_mask(text_mask, 0, off) * 0.60
        over(rgba, np.array(OUTLINE, np.float32), shadow_mask)
    over(rgba, np.array(WHITE, np.float32), text_mask)

    # --- downsample (premultiplied, LANCZOS) ---
    out = downsample_premultiplied(rgba, SS, S)
    out = fix_outer_edge(out)
    return Image.fromarray(out, "RGBA")


def fix_outer_edge(out_u8):
    """Pin the semi-transparent outer rim to the dark outline color so no white/black halo remains."""
    arr = out_u8.astype(np.float32)
    a = arr[..., 3]
    transparent = a <= 2.5
    near_trans = np.zeros_like(transparent)
    for dy in (-1, 0, 1):
        for dx in (-1, 0, 1):
            if dx == 0 and dy == 0:
                continue
            near_trans |= shift_mask(transparent.astype(np.float32), dx, dy) > 0.5
    edge = (a > 0) & (a < 255) & near_trans
    arr[edge, 0] = OUTLINE[0]
    arr[edge, 1] = OUTLINE[1]
    arr[edge, 2] = OUTLINE[2]
    tiny = (arr[..., 3] <= 1.5) & near_trans
    arr[tiny] = 0
    return np.clip(arr, 0, 255).astype(np.uint8)


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    frames = {}
    for s in SIZES:
        frames[s] = render_size(s)
        corner_a = [frames[s].getpixel(p)[3] for p in [(0, 0), (s - 1, 0), (0, s - 1), (s - 1, s - 1)]]
        print(f"rendered {s}x{s}: corner_alpha={corner_a}")

    frames[256].save(PNG_PATH, format="PNG")

    base = frames[256]
    others = [frames[s] for s in SIZES if s != 256]
    base.save(ICO_PATH, format="ICO", sizes=EXPECT_SIZES, append_images=others)
    print("wrote", ICO_PATH, os.path.getsize(ICO_PATH), "bytes")
    print("wrote", PNG_PATH, os.path.getsize(PNG_PATH), "bytes")


if __name__ == "__main__":
    main()
