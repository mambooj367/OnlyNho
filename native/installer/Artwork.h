#pragma once
#include <algorithm>
#include <cmath>
#include <gdiplus.h>

// Layout in 96 dpi units. The controls and the artwork use the same rectangles.
namespace art {
using namespace Gdiplus;
constexpr int width = 746, height = 428, split = 278;
constexpr float left = 314, content = 396;
constexpr ARGB bg = 0xff101822, card = 0xff182431, line = 0xff2b3a4b,
    white = 0xfff4f7ff, muted = 0xffafc0d5, mint = 0xff68e6c0, coral = 0xffff999a,
    violet = 0xffc0acff, ink = 0xff0a1921;

enum Control { Primary, Cancel, Desktop, Minimize, Close, Browse, Count };
const RectF bounds[] = {
    {540, 344, 170, 48}, {422, 344, 104, 48}, {left, 245, content, 50},
    {656, 7, 40, 32}, {698, 7, 40, 32}, {592, 161, 107, 28}
};

inline float unit(float t) { return std::clamp(t, 0.f, 1.f); }
inline float ease(float t) {
    float d = 1 - unit(t);
    return 1 - d * d * d;
}
inline ARGB blend(ARGB a, ARGB b, float t) {
    ARGB result = 0xff000000;
    for (int i : {0, 8, 16}) {
        float from = (a >> i) & 255, to = (b >> i) & 255;
        result |= ARGB(from + (to - from) * t + .5f) << i;
    }
    return result;
}

struct Canvas {
    Graphics g;
    const wchar_t* face;
    Canvas(HDC surface, float scale, const wchar_t* font) : g(surface), face(font) {
        g.ScaleTransform(scale, scale);
        g.SetSmoothingMode(SmoothingModeAntiAlias);
        g.SetTextRenderingHint(TextRenderingHintAntiAliasGridFit);
    }
    void text(const wchar_t* s, float x, float y, float w, float h, float size, ARGB color,
              bool bold = false, bool centered = false) {
        Font font(face, size, bold ? FontStyleBold : FontStyleRegular, UnitPixel);
        SolidBrush brush(color);
        StringFormat format;
        format.SetLineAlignment(StringAlignmentCenter);
        if (centered) format.SetAlignment(StringAlignmentCenter);
        g.DrawString(s, -1, &font, RectF(x, y, w, h), &format, &brush);
    }
    void box(float x, float y, float w, float h, float r, ARGB fill, ARGB border = 0, float weight = 1) {
        GraphicsPath p;
        float d = r * 2;
        p.AddArc(x, y, d, d, 180, 90);
        p.AddArc(x + w - d, y, d, d, 270, 90);
        p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
        p.AddArc(x, y + h - d, d, d, 90, 90);
        p.CloseFigure();
        if (fill) {
            SolidBrush brush(fill);
            g.FillPath(&brush, &p);
        }
        if (border) {
            Pen pen(border, weight);
            g.DrawPath(&pen, &p);
        }
    }
    void dot(float x, float y, float r, ARGB color) {
        SolidBrush brush(color);
        g.FillEllipse(&brush, x - r, y - r, r * 2, r * 2);
    }
    void stroke(float x, float y, float u, float v, ARGB color, float width = 1.7f) {
        Pen p(color, width);
        p.SetLineCap(LineCapRound, LineCapRound, DashCapRound);
        g.DrawLine(&p, x, y, u, v);
    }
    void star(float x, float y, float size, ARGB color) {
        GraphicsPath p;
        for (int i = 0; i < 4; ++i) {
            float a = (i == 0) ? size : (i == 2 ? -size : 0);
            float b = (i == 1) ? size : (i == 3 ? -size : 0);
            p.AddBezier(x+a, y+b, x+a*.32f-b*.04f, y+b*.32f+a*.04f,
                        x+(a-b)*.17f, y+(b+a)*.17f, x-b, y+a);
        }
        SolidBrush brush(color);
        g.FillPath(&brush, &p);
    }
    void orbit(float angle, float rx, float ry, ARGB color) {
        auto state = g.Save();
        g.TranslateTransform(split / 2.f, 167.f);
        g.RotateTransform(angle);
        Pen pen(color, 1.15f);
        g.DrawEllipse(&pen, -rx, -ry, rx * 2, ry * 2);
        g.Restore(state);
    }
    // Static glow, grid and orbits are rendered once, including on slower PCs.
    void background(const wchar_t* version) {
        g.Clear(Color(bg));
        LinearGradientBrush gradient(Point(0,0), Point(split, height), 0xff1c2040, 0xff171d31);
        g.FillRectangle(&gradient, 0, 0, split, height);
        for (int y = 15; y < height; y += 20)
            for (int x = 9; x < split; x += 20) dot(float(x), float(y), 1, 0x3aaca3ee);
        for (int i = 40; i > 0; --i)
            dot(split/2.f, 167, i * 3.4f, 0x068460ff);
        orbit(-26, 127, 58, 0x9c9381e8);
        orbit(38, 118, 69, 0x666caecb);
        text(L"OnlyNho", 0, 269, split, 54, 35, white, true, true);
        text(version, 0, 324, split, 27, 14, 0xffc5c3e7, false, true);
        stroke(split, 0, split, height, 0xff2a3450, 1);
        box(.5f, .5f, width-1, height-1, 16, 0, 0xff354256);
    }
    void node(float angle, float rx, float ry, float phase, float radius, ARGB color) {
        auto state = g.Save();
        g.TranslateTransform(split / 2.f, 167.f);
        g.RotateTransform(angle);
        float x = rx * std::cos(phase), y = ry * std::sin(phase);
        dot(x, y, radius+5, (color & 0xffffff) | 0x26000000);
        dot(x, y, radius+1.8f, 0xff252945);
        dot(x, y, radius, color);
        g.Restore(state);
    }
    void illustration(Image& logo, float enter, float motion) {
        float a = motion * .72f - (1-enter) * .52f;
        node(-26, 127, 58, a+3.45f, 6, mint);
        node(-26, 127, 58, a+.34f, 5, violet);
        node(38, 118, 69, -a+.16f, 6, 0xffffce76);
        node(38, 118, 69, -a+3.92f, 4, 0xff8ac9ff);
        star(54, 92, 8 * enter, violet);
        star(224, 178, 6 * enter, mint);
        star(84, 254, 4 * enter, white);
        float size = 144 - 25 * (1-enter);
        g.DrawImage(&logo, (split-size)/2, 166-size/2 + (1-enter)*15, size, size);
    }
    void folder() {
        box(333, 191, 24, 16, 3, 0, mint, 1.8f);
        stroke(333, 195, 333, 187, mint);
        stroke(333, 187, 341, 187, mint);
        stroke(341, 187, 345, 191, mint);
    }
    void check(float x, float y, float p, ARGB color) {
        float t = unit(p * 2.6f);
        if (t > 0) stroke(x-14, y, x-14 + 10*t, y+10*t, color, 4);
        t = unit((p-.38f)/.62f);
        if (t > 0) stroke(x-4, y+10, x-4 + 20*t, y+10-21*t, color, 4);
    }
};
} // namespace art
