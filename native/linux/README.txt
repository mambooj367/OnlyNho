OnlyNho 3.1.1 Preview dành cho Linux x86-64

MỞ ỨNG DỤNG

Giải nén gói .tar.gz vào thư mục cá nhân rồi mở tệp OnlyNho.
Bạn cũng có thể mở Terminal ngay trong thư mục vừa giải nén và chạy

    ./OnlyNho

Nếu trình giải nén làm mất quyền thực thi, chạy chmod +x OnlyNho một lần.
Không cần cài riêng .NET, không cần sudo. Có thể dùng ngoại tuyến.

CÀI ĐẶT TÙY CHỌN

Vào Cài đặt → Quản lý cài đặt Linux hoặc chạy ./OnlyNho --install.
Mặc định ứng dụng nằm ở ~/.local/opt/OnlyNho và có trong menu ứng dụng.
Để chọn vị trí khác, bấm Đổi thư mục rồi chọn thư mục cha. Bộ cài tạo
thư mục OnlyNho bên trong. Hãy chọn nơi có quyền ghi và chạy chương trình.

Khi đổi vị trí, nút Chuyển và cài sẽ chuyển cả tệp và thư mục con trong
thư mục ứng dụng cũ. Liên kết tượng trưng và tệp không chuyển được sẽ
ở lại. Nếu có cảnh báo, kiểm tra thư mục cũ trước khi dọn. Để gỡ, mở lại
màn hình quản lý cài đặt rồi bấm Gỡ cài đặt và xác nhận.

DỮ LIỆU VÀ PHÍM TẮT

Bản nháp tự lưu ở ~/.local/share/OnlyNho/Preview2/workspace.json.
Nếu đã đặt XDG_DATA_HOME, đường dẫn bắt đầu từ thư mục đó. Gỡ hoặc
chuyển vị trí cài đặt vẫn giữ bản nháp. Dùng Ctrl + S để lưu tệp riêng
.onlynho-board, Ctrl + O để mở, Ctrl + Shift + S để xuất ảnh PNG.
Phông Mono, Sans, Serif dùng DejaVu thay cho Consolas, Arial, Georgia.
Hình dáng chữ có thể khác Windows. Tên phông trong tệp vẫn được giữ.

F1 mở danh sách phím tắt. F11 chuyển toàn màn hình. Giữ Shift và lăn
chuột để chọn nhanh công cụ. Dùng chuột giữa kéo vùng làm việc. Khi gõ
chữ, nhấn Ctrl + M để mở ký hiệu toán học.
Trong đồ thị, kéo chuột trái trên nền trống để chọn vùng ở cả chế độ
Con trỏ và Di chuyển. Dùng Di chuyển để kéo từng đỉnh.

TƯƠNG THÍCH

Dành cho desktop Linux x86-64 dùng glibc và X11, hoặc Wayland có XWayland.
Cần thư viện X11, Fontconfig, ICU và thư viện chuẩn C++ của hệ thống.
Nên có GTK 3 hoặc cổng chọn tệp của desktop (xdg-desktop-portal).
Thư viện đồ họa được giải nén tự động trong ~/.net khi chạy lần đầu.

Nếu gặp lỗi hiển thị, thử chạy ./OnlyNho --software để vẽ bằng CPU.
Nếu ứng dụng báo lỗi DISPLAY, hãy mở trong phiên đồ họa có X11/XWayland.
Nếu gặp lỗi khởi động, xem startup-error.txt trong thư mục bản nháp.
Xem giấy phép thư viện ở Notices.txt hoặc trong Cài đặt.
