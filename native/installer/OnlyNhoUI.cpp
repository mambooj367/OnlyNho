#define NOMINMAX
#include <windows.h>
#include <commctrl.h>
#include <shobjidl.h>
#include <shlwapi.h>
#include "Artwork.h"
#include <string>

namespace {
using namespace art;
constexpr UINT resultMessage = WM_APP + 1;
constexpr auto className = L"OnlyNho.Setup";
constexpr auto shortcut = L"Tạo lối tắt trên màn hình nền";

enum class Page { Options, Working, Success, Failed };

// The main thread runs the NSIS script. All window and GDI+ objects belong to
// the UI thread. A confirmation event starts extraction, a message ends it.
struct Session {
    wchar_t version[100], logo[1024], path[1024], product[100];
    wchar_t original[1024];
    bool remove, update, desktop, launch, canceled, moving, leftovers;
    HANDLE ready, thread;
    HWND window;
} session{};

struct Surface {
    HDC dc{};
    HBITMAP bitmap{}, previous{};
    void* pixels{};
    void create(HDC ref, int w, int h) {
        dc = CreateCompatibleDC(ref);
        BITMAPINFO info{};
        info.bmiHeader.biSize = sizeof(BITMAPINFOHEADER);
        info.bmiHeader.biWidth = w;
        info.bmiHeader.biHeight = -h;
        info.bmiHeader.biPlanes = 1;
        info.bmiHeader.biBitCount = 32;
        bitmap = CreateDIBSection(ref, &info, DIB_RGB_COLORS, &pixels, nullptr, 0);
        previous = (HBITMAP)SelectObject(dc, bitmap);
    }
    // A 2x2 box filter keeps thin lettering and curves smooth even on drivers
    // that use nearest-neighbour filtering for StretchBlt.
    void reduceTo(Surface& target, int w, int h) {
        GdiFlush();
        auto* dest = static_cast<BYTE*>(target.pixels);
        auto* row = static_cast<BYTE*>(pixels);
        for (int y = 0; y < h; ++y, row += w*16) {
            auto* next = row + w*8;
            for (int i = 0; i < w*8; i += 8)
                for (int c = i; c < i+4; ++c)
                    *dest++ = BYTE((row[c]+row[c+4]+next[c]+next[c+4]+2)/4);
        }
    }
    ~Surface() {
        if (dc) {
            SelectObject(dc, previous);
            DeleteObject(bitmap);
            DeleteDC(dc);
        }
    }
};

struct Wizard {
    HWND window{}, button[Count]{};
    Page page = Page::Options;
    Surface base, layer, frame, outgoing;
    int samples = 1;
    wchar_t path[1026]{};

    Bitmap* logo{};
    const wchar_t* face = L"Segoe UI";
    const wchar_t* headline{};
    const wchar_t* action{};
    float scale = 1, hover[Count]{}, toggle = 0, motion = 0;
    bool animate = true, keyboard = false;
    ULONGLONG opened{}, changed{}, last{};
    int px(float x) const { return int(x * scale + .5f); }

    void wake() {
        SetTimer(window, 1, 15, nullptr);
        InvalidateRect(window, nullptr, FALSE);
    }

    void show(Page next) {
        if (animate && next != Page::Options)
            BitBlt(outgoing.dc, 0, 0, px(width), px(height), frame.dc, 0, 0, SRCCOPY);
        page = next;
        changed = GetTickCount64();
        bool remove = session.remove;
        bool options = page == Page::Options, busy = page == Page::Working;
        if (options) {
            headline = remove ? L"Gỡ cài đặt OnlyNho?" :
                session.update ? L"Cài lại OnlyNho" : L"Cài đặt OnlyNho";
            action = remove ? L"Gỡ cài đặt" : session.moving ? L"Chuyển và cài" : session.update ? L"Cài lại" : L"Cài đặt";
        } else if (busy) {
            headline = remove ? L"Đang gỡ OnlyNho" : session.moving ? L"Đang chuyển OnlyNho" : L"Đang cài đặt OnlyNho";
        } else if (page == Page::Failed) {
            headline = remove ? L"Chưa thể gỡ OnlyNho" : L"Chưa thể cài đặt";
            action = L"Đóng";
        } else {
            headline = remove ? L"Đã gỡ OnlyNho" : L"Cài đặt thành công";
            action = remove ? L"Đóng" : L"Mở OnlyNho";
        }
        // Render the folder and instructions just once, not on every hover frame.
        if (options || busy) {
            Canvas c(base.dc, scale*samples, face);
            if (options) drawOptions(c);
            else {
                SolidBrush clear(bg);
                c.g.FillRectangle(&clear, split+2, 48, width-split-6, 260);
            }
        }
        SetWindowText(window, headline);
        SetWindowText(button[Primary], action);
        SetWindowText(button[Cancel], options ? L"Hủy" : L"Đóng");
        ShowWindow(button[Browse], options && !remove ? SW_SHOWNA : SW_HIDE);
        ShowWindow(button[Desktop], options && !remove ? SW_SHOWNA : SW_HIDE);
        ShowWindow(button[Primary], busy ? SW_HIDE : SW_SHOWNA);
        ShowWindow(button[Cancel], options || (page == Page::Success && !remove) ? SW_SHOWNA : SW_HIDE);
        EnableWindow(button[Close], !busy);
        SetFocus(button[busy ? Minimize : options && remove ? Cancel : Primary]);
        wake();
    }

    void browse() {
        IFileOpenDialog* dialog = nullptr;
        if (FAILED(CoCreateInstance(CLSID_FileOpenDialog, nullptr, CLSCTX_INPROC_SERVER, IID_PPV_ARGS(&dialog)))) {
            MessageBox(window, L"Không thể mở hộp chọn thư mục.", L"OnlyNho", MB_ICONERROR);
            return;
        }
        dialog->SetOptions(FOS_PICKFOLDERS | FOS_FORCEFILESYSTEM | FOS_PATHMUSTEXIST | FOS_DONTADDTORECENT);
        dialog->SetTitle(L"Chọn thư mục chứa ứng dụng OnlyNho");
        IShellItem* folder = nullptr;
        if (SUCCEEDED(dialog->Show(window)) && SUCCEEDED(dialog->GetResult(&folder))) {
            PWSTR selected = nullptr;
            if (SUCCEEDED(folder->GetDisplayName(SIGDN_FILESYSPATH, &selected))) {
                wchar_t dest[MAX_PATH]{};
                bool fits = wcslen(selected) + wcslen(session.product) + 18 < MAX_PATH;
                if (fits) {
                    lstrcpy(dest, selected);
                    if (lstrcmpi(PathFindFileName(dest), session.product))
                        PathAppend(dest, session.product);
                }
                bool same = fits && !lstrcmpi(session.original, dest);
                if (fits && !same && session.original[0] && PathIsPrefix(session.original, dest)) {
                    MessageBox(window, L"Hãy chọn nơi nằm ngoài thư mục cài đặt cũ.", L"OnlyNho", MB_ICONWARNING);
                } else if (!fits || (!same && PathFileExists(dest) && !PathIsDirectoryEmpty(dest))) {
                    MessageBox(window, fits ? L"Thư mục ứng dụng đã có dữ liệu. Hãy chọn nơi khác." :
                        L"Đường dẫn quá dài. Hãy chọn thư mục gần ổ đĩa hơn.", L"OnlyNho", MB_ICONWARNING);
                } else {
                    lstrcpy(session.path, dest);
                    session.moving = session.original[0] && !same;
                    show(Page::Options);
                }
                CoTaskMemFree(selected);
            }
            folder->Release();
        }
        dialog->Release();
        wake();
    }

    void click(int id) {
        if (id == Minimize) {
            ShowWindow(window, SW_MINIMIZE);
        } else if (page == Page::Working) {
            return;
        } else if (id == Browse) {
            browse();
        } else if (id == Desktop) {
            wake();
        } else if (id == Primary && page == Page::Options) {
            session.desktop = SendMessage(button[Desktop], BM_GETCHECK, 0, 0) == BST_CHECKED;
            show(Page::Working);
            SetEvent(session.ready);
        } else {
            session.canceled = page == Page::Options;
            session.launch = id == Primary && page == Page::Success && !session.remove;
            DestroyWindow(window);
        }
    }

    void drawOptions(Canvas& c) {
        SolidBrush clear(bg);
        c.g.FillRectangle(&clear, split+2, 48, width-split-6, 194);
        lstrcpy(path, session.path);
        Font f(face, 13, FontStyleRegular, UnitPixel);
        RectF area;
        c.g.MeasureString(path, -1, &f, PointF(), &area);
        if (area.Width > 320) {
            if (auto* end = wcsrchr(path, L'\\')) {
                size_t at = end-path+1;
                path[at] = 0;
                c.g.MeasureString(path, -1, &f, PointF(), &area);
                if (area.Width > 320) {
                    wchar_t parent[1024];
                    lstrcpy(parent, path);
                    PathCompactPathEx(path, parent, 36, 0);
                }
                lstrcat(path, L"\n");
                lstrcat(path, session.path+at);
            }
        }
        c.text(headline, left-2, 56, content+4, 48, 28, white, true);
        auto info = session.remove ? L"OnlyNho sẽ được gỡ khỏi tài khoản Windows này." :
            session.moving ? L"OnlyNho sẽ chuyển cả thư mục cũ và các tệp\nbên trong đến vị trí mới. Bản nháp giữ nguyên." :
            session.update ? L"Hãy đóng OnlyNho trước khi cài lại.\nBản nháp của bạn sẽ được giữ nguyên." :
            L"Cài cho tài khoản Windows hiện tại.\nBạn có thể mở OnlyNho từ menu Start.";
        c.text(info, left, 103, content, 44, 15, muted);
        c.box(left, 155, content, 84, 13, card, line);
        c.folder();
        c.text(session.moving ? L"Thư mục mới" : L"Thư mục cài đặt", 372, 165, 320, 22, 14, white, true);
        c.text(path, 372, 190, 326, 38, 13, muted);
        if (session.remove) {
            c.text(L"Bản nháp và tài liệu đã lưu sẽ được giữ lại.", left, 242, content, 54, 15, mint);
        }
    }

    void status(Canvas& c, float time) {
        const bool busy = page == Page::Working, error = page == Page::Failed;
        bool remove = session.remove;
        float x = left+content/2, y = 103;
        ARGB color = error ? coral : mint;
        float r = 35 * ease(time/240);
        c.dot(x, y, r+7, blend(bg, color, .05f));
        c.dot(x, y, r, blend(bg, color, .14f));
        if (busy) {
            Pen arc(mint, 3.2f);
            arc.SetLineCap(LineCapRound, LineCapRound, DashCapRound);
            c.g.DrawArc(&arc, x-17, y-17, 34.f, 34.f, animate ? time*.38f : 45.f, 250.f);
        } else if (error) {
            c.stroke(x, y-13, x, y+4, color, 3.5f);
            c.dot(x, y+13, 2.4f, color);
        } else {
            c.check(x, y, ease((time-95)/335), color);
        }
        c.text(headline, left-4, 162, content+8, 48, 26, white, true, true);
        const wchar_t* sub;
        if (busy) {
            sub = remove ? L"Đang dọn các tệp ứng dụng…" : session.moving ? L"Đang cài đặt và chuyển các tệp sang thư mục mới…" : L"Đang giải nén và cài đặt ứng dụng…";
        } else if (error) {
            sub = L"Hãy đóng OnlyNho, kiểm tra quyền ghi vào thư mục cài đặt rồi thử lại.";
        } else {
            sub = remove ? L"Bản nháp và tài liệu đã lưu vẫn còn trên máy." :
                session.leftovers ? L"Một số tệp vẫn ở thư mục cũ. Hãy kiểm tra trước khi xóa thư mục đó." :
                session.moving ? L"Đã chuyển thư mục OnlyNho và các tệp bên trong sang vị trí mới." :
                session.desktop ? L"Mở OnlyNho từ màn hình nền hoặc menu Start." :
                                  L"Bạn có thể mở OnlyNho từ menu Start.";
        }
        c.text(sub, left+5, 212, content-10, 56, 15, muted, false, true);
        if (busy) {
            c.box(left+28, 363, content-56, 6, 3, line);
            float wave = .5f - .5f * std::cos(time * .0055f);
            c.box(left+28 + (content-152)*wave, 363, 96, 6, 3, mint);
        }
    }

    void control(Canvas& c, int id) {
        const RectF b = bounds[id];
        float hot = hover[id], x = b.X + b.Width/2, y = b.Y + b.Height/2;
        bool down = (SendMessage(button[id], BM_GETSTATE, 0, 0) & BST_PUSHED) != 0;
        if (id == Minimize || id == Close) {
            c.box(b.X, b.Y, b.Width, b.Height, 8, blend(bg, id == Close ? 0xffb94455 : line, hot));
            if (id == Minimize) c.stroke(x-6, y, x+6, y, muted, 1.4f);
            else {
                ARGB color = page == Page::Working ? line : blend(muted, white, hot);
                c.stroke(x-5, y-5, x+5, y+5, color, 1.6f);
                c.stroke(x-5, y+5, x+5, y-5, color, 1.6f);
            }
        } else if (id == Browse) {
            c.box(b.X, b.Y, b.Width, b.Height, 8, blend(0xff203d40, 0xff285554, hot));
            c.text(L"Đổi thư mục", b.X, b.Y, b.Width, b.Height, 13, mint, true, true);
        } else if (id == Desktop) {
            c.box(b.X, b.Y, b.Width, b.Height, 11, blend(bg, card, hot));
            c.box(334, y-9, 21, 14, 2, 0, muted, 1.6f);
            c.stroke(344.5f, y+5, 344.5f, y+9, muted);
            c.stroke(339.5f, y+9, 349.5f, y+9, muted);
            c.text(shortcut, 372, b.Y, 270, b.Height, 15, white);
            c.box(652, y-11, 42, 22, 11, blend(0xff415166, mint, toggle));
            c.dot(663+20*toggle, y, down ? 7 : 8, blend(white, ink, toggle));
        } else {
            bool primary = id == Primary;
            ARGB main = primary ? (session.remove && page == Page::Options ? coral : mint) : card;
            ARGB fill = blend(main, down ? ink : white, down ? .16f : hot*(primary ? .16f : .06f));
            float press = down ? 1.5f : 0.f;
            c.box(b.X+press, b.Y+press, b.Width-press*2, b.Height-press*2, 12, fill, primary ? 0 : line);
            bool arrow = primary && !session.remove && page != Page::Failed;
            c.text(primary ? action : page == Page::Options ? L"Hủy" : L"Đóng", b.X, b.Y+press,
                   b.Width-(arrow ? 23 : 0), b.Height, 15, primary ? ink : white, true, true);
            if (arrow) {
                x += ((page == Page::Success || session.moving) ? 62 : 48) + hot*3;
                y += press;
                c.stroke(x-7, y, x+7, y, ink, 2);
                c.stroke(x+1, y-6, x+7, y, ink, 2);
                c.stroke(x+1, y+6, x+7, y, ink, 2);
            }
        }
        if (keyboard && GetFocus() == button[id])
            c.box(b.X-3, b.Y-3, b.Width+6, b.Height+6, 14, 0, violet, 2);
    }

    void render() {
        auto now = GetTickCount64();
        float time = animate ? float(now-changed) : 1000.f;
        float intro = animate ? float(now-opened) : 1000.f;
        float dt = std::min(32.f, float(now-last));
        last = now;
        bool busy = page == Page::Working;
        if (busy && animate) motion += dt * .001f;
        bool more = animate && (busy || time < 480 || intro < 720);
        auto move = [&](float& value, bool on) {
            float target = on ? 1 : 0;
            value += (target-value) * (animate ? 1-std::exp(-dt/53) : 1);
            if (std::abs(target-value) < .01f) value = target;
            else more = true;
        };
        move(toggle, SendMessage(button[Desktop], BM_GETCHECK, 0, 0) == BST_CHECKED);
        int w = px(width), h = px(height);
        HDC target = samples > 1 ? layer.dc : frame.dc;
        BitBlt(target, 0, 0, w*samples, h*samples, base.dc, 0, 0, SRCCOPY);
        if (page == Page::Options && intro < 305) {
            int offset = px(13*(1-ease(intro/305))) * samples;
            int x = px(left-4)*samples, y = px(52)*samples;
            BitBlt(target, x, y+offset, px(content+8)*samples, px(244)*samples, base.dc, x, y, SRCCOPY);
        }
        paint(target, time, intro, move);
        if (samples > 1) layer.reduceTo(frame, w, h);
        if (time < 215 && page != Page::Options) {
            int x = px(split+1);
            BLENDFUNCTION fade{AC_SRC_OVER, 0, BYTE(255*(1-ease(time/215))), 0};
            AlphaBlend(frame.dc, x, 0, w-x, h, outgoing.dc, x, 0, w-x, h, fade);
        }
        if (!more) KillTimer(window, 1);
    }

    template<class Transition>
    void paint(HDC target, float time, float intro, Transition move) {
        Canvas c(target, scale*samples, face);
        c.illustration(*logo, ease(intro / 680), motion);
        if (page != Page::Options) {
            auto state = c.g.Save();
            c.g.TranslateTransform(0.f, 13*(1-ease(time/305)));
            status(c, time);
            c.g.Restore(state);
        }
        c.stroke(left, 317, left+content, 317, line, 1);
        POINT pos;
        GetCursorPos(&pos);
        HWND hot = WindowFromPoint(pos);
        for (int i=0; i<Count; ++i) {
            if (!IsWindowVisible(button[i])) continue;
            move(hover[i], button[i] == hot && IsWindowEnabled(button[i]));
            control(c, i);
        }
    }

    // Native buttons handle focus, accessibility and keyboard activation. Paint
    // their pixels from the same back buffer as the rest of the window.
    static LRESULT CALLBACK buttonProc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp, UINT_PTR, DWORD_PTR data) {
        auto& self = *reinterpret_cast<Wizard*>(data);
        switch (msg) {
        case WM_ERASEBKGND: return 1;
        case WM_PAINT: {
            PAINTSTRUCT ps;
            HDC dc = BeginPaint(hwnd, &ps);
            POINT p{};
            MapWindowPoints(hwnd, self.window, &p, 1);
            BitBlt(dc, 0, 0, ps.rcPaint.right, ps.rcPaint.bottom, self.frame.dc, p.x, p.y, SRCCOPY);
            EndPaint(hwnd, &ps);
            return 0;
        }
        case WM_MOUSEMOVE: {
            TRACKMOUSEEVENT track{sizeof(track), TME_LEAVE, hwnd, 0};
            TrackMouseEvent(&track);
            self.wake();
            break;
        }
        case WM_SETCURSOR:
            SetCursor(LoadCursor(nullptr, IDC_HAND));
            return TRUE;
        case WM_LBUTTONDOWN:
            self.keyboard = false;
            [[fallthrough]];
        case WM_LBUTTONUP:
        case WM_MOUSELEAVE:
        case WM_SETFOCUS:
        case WM_KILLFOCUS:
        case WM_KEYDOWN:
        case WM_KEYUP:
            self.wake();
        }
        return DefSubclassProc(hwnd, msg, wp, lp);
    }

    static LRESULT CALLBACK proc(HWND hwnd, UINT msg, WPARAM wp, LPARAM lp) {
        auto* self = reinterpret_cast<Wizard*>(GetWindowLongPtr(hwnd, GWLP_USERDATA));
        if (!self) return DefWindowProc(hwnd, msg, wp, lp);
        switch (msg) {
        case WM_SIZE:
            if (wp != SIZE_MINIMIZED) self->wake();
            break;
        case WM_TIMER:
            if (wp == 1) {
                if (IsIconic(hwnd)) KillTimer(hwnd, 1);
                else InvalidateRect(hwnd, nullptr, FALSE);
            }
            return 0;
        case WM_ERASEBKGND: return 1;
        case WM_PAINT: {
            PAINTSTRUCT ps;
            HDC dc = BeginPaint(hwnd, &ps);
            self->render();
            BitBlt(dc, 0, 0, self->px(width), self->px(height), self->frame.dc, 0, 0, SRCCOPY);
            EndPaint(hwnd, &ps);
            return 0;
        }
        case WM_LBUTTONDOWN:
            self->keyboard = false;
            ReleaseCapture();
            SendMessage(hwnd, WM_NCLBUTTONDOWN, HTCAPTION, GetMessagePos());
            return 0;
        case WM_COMMAND:
            if (HIWORD(wp) == BN_CLICKED && lp && LOWORD(wp) < Count) self->click(LOWORD(wp));
            return 0;
        case WM_CLOSE:
            self->click(Close);
            return 0;
        case WM_DESTROY:
            PostQuitMessage(0);
            return 0;
        case resultMessage:
            session.leftovers = wp == 2;
            self->show(wp ? Page::Success : Page::Failed);
            return 0;
        }
        return DefWindowProc(hwnd, msg, wp, lp);
    }

    void run() {
        HINSTANCE app = GetModuleHandle(nullptr);
        WNDCLASS wc{};
        wc.style = CS_DROPSHADOW;
        wc.hInstance = app;
        wc.lpfnWndProc = proc;
        wc.lpszClassName = className;
        wc.hIcon = LoadIcon(app, MAKEINTRESOURCE(103)); // NSIS application icon
        wc.hCursor = LoadCursor(nullptr, IDC_ARROW);
        if (!RegisterClass(&wc)) return;
        RECT work;
        SystemParametersInfo(SPI_GETWORKAREA, 0, &work, 0);
        BOOL animations = TRUE;
        SystemParametersInfo(SPI_GETCLIENTAREAANIMATION, 0, &animations, 0);
        animate = animations;
        HDC screen = GetDC(nullptr);
        scale = std::min({GetDeviceCaps(screen, LOGPIXELSX)/96.f,
            (work.right-work.left-16)/float(width), (work.bottom-work.top-16)/float(height)});
        int w = px(width), h = px(height);
        // Supersample fine curves at standard DPI, use native pixels at high DPI.
        samples = scale < 1.5f ? 2 : 1;
        frame.create(screen, w, h);
        if (samples > 1) layer.create(screen, w*samples, h*samples);
        if (animate) outgoing.create(screen, w, h);
        base.create(screen, w*samples, h*samples);
        ReleaseDC(nullptr, screen);
        FontFamily fonts(face);
        if (fonts.GetLastStatus() != Ok) {
            FontFamily fallback(L"Liberation Sans");
            face = fallback.GetLastStatus() == Ok ? L"Liberation Sans" : L"Arial";
        }
        if (!base.bitmap || !frame.bitmap || (samples > 1 && !layer.bitmap) || (animate && !outgoing.bitmap)) return;
        {
            Canvas c(base.dc, scale*samples, face);
            c.background(session.version);
        }
        Bitmap source(session.logo);
        // Pre-scale the icon once, not on every animation frame.
        Bitmap icon(px(144)*samples, px(144)*samples, PixelFormat32bppPARGB);
        {
            Graphics painter(&icon);
            painter.SetInterpolationMode(InterpolationModeHighQualityBicubic);
            painter.DrawImage(&source, 0, 0, px(144)*samples, px(144)*samples);
        }
        logo = &icon;
        window = CreateWindowEx(WS_EX_APPWINDOW | WS_EX_CONTROLPARENT, className, L"OnlyNho",
            WS_POPUP | WS_SYSMENU | WS_MINIMIZEBOX,
            (work.left+work.right-w)/2, (work.top+work.bottom-h)/2,
            w, h, nullptr, nullptr, app, nullptr);
        if (!window) return;
        session.window = window;
        SetWindowRgn(window, CreateRoundRectRgn(0, 0, w+1, h+1, px(32), px(32)), FALSE);
        const wchar_t* labels[] = {L"", L"", shortcut, L"Thu nhỏ", L"Đóng cửa sổ", L"Đổi thư mục"};
        for (int i=0; i<Count; ++i) {
            const auto& b = bounds[i];
            button[i] = CreateWindow(L"BUTTON", labels[i], WS_VISIBLE | WS_CHILD | WS_TABSTOP |
                (i == Desktop ? BS_AUTOCHECKBOX : BS_PUSHBUTTON), px(b.X), px(b.Y), px(b.Width),
                px(b.Height), window, HMENU(INT_PTR(i)), app, nullptr);
            if (!button[i] || !SetWindowSubclass(button[i], buttonProc, 0, DWORD_PTR(this))) {
                DestroyWindow(window);
                return;
            }
        }
        SetWindowLongPtr(window, GWLP_USERDATA, LONG_PTR(this));
        toggle = session.desktop ? 1 : 0;
        SendMessage(button[Desktop], BM_SETCHECK, session.desktop ? BST_CHECKED : BST_UNCHECKED, 0);
        opened = last = GetTickCount64();
        show(Page::Options);
        ShowWindow(window, SW_SHOWNORMAL);
        SetForegroundWindow(window);
        SetFocus(button[session.remove ? Cancel : Primary]);
        MSG m;
        while (GetMessage(&m, nullptr, 0, 0) > 0) {
            if (m.message == WM_KEYDOWN) {
                keyboard = true;
                if (m.wParam == VK_ESCAPE) { click(Close); continue; }
                if (m.wParam == VK_TAB) {
                    SetFocus(GetNextDlgTabItem(window, GetFocus(), GetKeyState(VK_SHIFT) < 0));
                    continue;
                }
                if (m.wParam == VK_RETURN) {
                    if (!(m.lParam & (1L << 30)) && IsChild(window, GetFocus()))
                        SendMessage(GetFocus(), BM_CLICK, 0, 0);
                    continue;
                }
            }
            TranslateMessage(&m);
            DispatchMessage(&m);
        }
        UnregisterClass(className, app);
    }
};

DWORD WINAPI uiThread(void*) {
    ULONG_PTR token;
    GdiplusStartupInput input;
    if (GdiplusStartup(&token, &input, nullptr) == Ok) {
        HRESULT init = OleInitialize(nullptr);
        Wizard().run();
        if (SUCCEEDED(init)) OleUninitialize();
        GdiplusShutdown(token);
    }
    return 0;
}

void join() {
    if (session.thread) {
        WaitForSingleObject(session.thread, INFINITE);
        CloseHandle(session.thread);
    }
    CloseHandle(session.ready);
}
// Move only children of the registered product folder. Never merge existing
// folders or follow junctions. A failed move leaves the source in place.
void moveContents(const std::wstring& from, const std::wstring& to, bool root) {
    if (from.size() >= MAX_PATH-3 || to.size() >= MAX_PATH-3 ||
        (GetFileAttributes(from.c_str()) & FILE_ATTRIBUTE_REPARSE_POINT) ||
        (GetFileAttributes(to.c_str()) & FILE_ATTRIBUTE_REPARSE_POINT)) return;
    WIN32_FIND_DATA data{};
    HANDLE search = FindFirstFile((from + L"\\*").c_str(), &data);
    if (search == INVALID_HANDLE_VALUE) return;
    do {
        auto name = data.cFileName;
        if (!lstrcmp(name, L".") || !lstrcmp(name, L"..") ||
            (data.dwFileAttributes & FILE_ATTRIBUTE_REPARSE_POINT)) continue;
        if (root && (!lstrcmpi(name, L"OnlyNho.exe") || !lstrcmpi(name, L"Uninstall.exe"))) continue;
        auto src = from + L"\\" + name, dst = to + L"\\" + name;
        if (data.dwFileAttributes & FILE_ATTRIBUTE_DIRECTORY) {
            if (MoveFile(src.c_str(), dst.c_str())) continue;
            if ((GetLastError() == ERROR_NOT_SAME_DEVICE || !PathIsSameRoot(src.c_str(), dst.c_str())) &&
                CreateDirectory(dst.c_str(), nullptr)) {
                moveContents(src, dst, false);
                RemoveDirectory(src.c_str());
            }
        } else {
            MoveFileEx(src.c_str(), dst.c_str(), MOVEFILE_COPY_ALLOWED | MOVEFILE_WRITE_THROUGH);
        }
    } while (FindNextFile(search, &data));
    FindClose(search);
}
} // namespace

extern "C" __declspec(dllexport) void Relocate(HWND, int, wchar_t*, void*, void*) {
    if (session.moving) moveContents(session.original, session.path, true);
}

// Unicode NSIS plug-in ABI. $0 is the command/result, $1..$4 are the
// version, icon path, installation directory and desktop shortcut choice.
extern "C" __declspec(dllexport) void Begin(HWND, int n, wchar_t* vars, void*, void*) {
    session.remove = !lstrcmp(vars, L"remove");
    session.update = !lstrcmp(vars, L"update");
    lstrcpyn(session.version, vars+n, 100);
    lstrcpyn(session.logo, vars+n*2, 1024);
    lstrcpyn(session.path, vars+n*3, 1024);
    lstrcpyn(session.product, vars+n*5, 100);
    lstrcpyn(session.original, vars+n*6, 1024);
    if (lstrcmpi(PathFindFileName(session.original), session.product)) session.original[0] = 0;
    session.desktop = vars[n*4] == L'1';
    session.ready = CreateEvent(nullptr, TRUE, FALSE, nullptr);
    if (!session.ready) return;
    session.thread = CreateThread(nullptr, 0, uiThread, nullptr, 0, nullptr);
    HANDLE wait[] = {session.ready, session.thread};
    if (session.thread && WaitForMultipleObjects(2, wait, FALSE, INFINITE) == WAIT_OBJECT_0) {
        lstrcpyn(vars+n*3, session.path, n);
        lstrcpy(vars, L"confirmed");
        lstrcpy(vars+n*4, session.desktop ? L"1" : L"0");
    } else {
        join();
        if (session.canceled) lstrcpy(vars, L"cancel");
    }
}

extern "C" __declspec(dllexport) void Finish(HWND, int, wchar_t* vars, void*, void*) {
    PostMessage(session.window, resultMessage, !lstrcmp(vars, L"partial") ? 2 : !lstrcmp(vars, L"done"), 0);
    join();
    lstrcpy(vars, session.launch ? L"launch" : L"close");
}
