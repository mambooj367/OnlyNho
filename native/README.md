# OnlyNho 3.1.1

OnlyNho dành cho Windows x64 và có bản thử nghiệm Linux x86-64. Hai bản dùng chung Bảng vẽ, Đồ thị, chế độ Chia đôi và định dạng tài liệu. Ứng dụng dùng Avalonia 11.3.18, SkiaSharp 2.88.9 và .NET 10. Các gói chạy trực tiếp trên desktop và đã kèm .NET.

## Linux Preview

Để mở bộ cài, giữ đuôi `.run` và chạy trong thư mục tải về

```bash
chmod +x OnlyNho-3.1.1-preview-linux-x64.run
./OnlyNho-3.1.1-preview-linux-x64.run
```

Không cần sudo. Nếu dùng bản di động, giải nén gói `.tar.gz` và mở `OnlyNho`. Trong Terminal tại thư mục vừa giải nén, dùng `./OnlyNho`. Vào **Cài đặt → Quản lý cài đặt Linux** hoặc chạy `./OnlyNho --install` để cài cho tài khoản hiện tại, đổi thư mục hoặc gỡ. Mặc định bộ cài dùng `~/.local/opt/OnlyNho`. Bản nháp nằm tại `$XDG_DATA_HOME/OnlyNho/Preview2/workspace.json`, mặc định dưới `~/.local/share`.

Bản thử yêu cầu glibc, X11 hoặc XWayland. Ứng dụng ưu tiên GLX và có thể chuyển sang vẽ bằng CPU. Để chọn CPU ngay khi mở, dùng `./OnlyNho --software`. Các phông Mono, Sans và Serif dùng DejaVu đi kèm, giữ tên phông tương ứng của Windows khi lưu. Xem thêm [hướng dẫn Linux](linux/README.txt).

## Cách sử dụng

Chạy tệp EXE trên Windows 10/11 x64. Tệp chưa được ký Authenticode. Một số thư viện native được .NET tự giải nén vào thư mục tạm khi chạy lần đầu.

- **Bảng vẽ** luôn mở khi khởi động. Bảng có bút, đường thẳng, tẩy tròn hoặc vuông, chọn từng phần sau khi tẩy, kéo, đổi kích thước, xoay, lật, chữ nhiều màu, ảnh và bảng. Nét vẽ dùng đường cong vector. Bảng lớn giữ một lớp hình ở đúng độ phân giải hiện tại. Khi zoom, đổi DPI hoặc kết thúc kéo, ứng dụng dựng lại từ vector.
- **Ô chữ** mới dùng Consolas và tự co giãn theo nội dung. Nhấn Enter để xuống dòng. Kéo góc dưới bên phải để thay đổi cỡ chữ từ 8 đến 128 px.
- **Ký hiệu toán học** có trong thanh định dạng khi đang nhập chữ. Nhấn ∑ hoặc Ctrl + M để mở bảng, chọn nhóm rồi bấm ký hiệu để chèn tại con trỏ hoặc thay phần đang bôi đen. Di chuột lên ký hiệu để xem cách gõ nhanh. Nhấn Esc để đóng bảng và tiếp tục nhập.
- **Chỉnh ảnh** bằng công cụ Chọn. Kéo tay nắm tròn phía trên để xoay hoặc kéo góc dưới bên phải để đổi kích thước theo trục của ảnh. Giữ Shift để giữ tỉ lệ. Khung nét đứt chạy trong lúc chỉnh và dừng khi thả chuột. Bạn có thể tắt hiệu ứng trong Cài đặt bằng **Giảm chuyển động**.
- **Gõ nhanh** bằng cách nhập \sqrt, \pi, \leq, \sum, ^2 hoặc _1 rồi nhấn Tab để chèn √, π, ≤, ∑, ² hoặc ₁. Các ký hiệu là văn bản Unicode và có thể sao chép. Ô chữ không dàn trang công thức LaTeX.
- **Làm mượt nét vẽ** bật sẵn trong Cài đặt. Bộ lọc giảm rung ở các điểm bên trong nét vẽ, giữ nguyên điểm đầu và vị trí đầu bút. Tắt tùy chọn này nếu muốn lưu trực tiếp các điểm lấy mẫu. Thay đổi chỉ áp dụng cho nét vẽ mới.
- **Tẩy** dùng chỉ mục không gian để tìm nét gần con trỏ. Khi kéo, ứng dụng hiển thị phần giấy và các đối tượng bên dưới vùng tẩy. Khi thả, ứng dụng ghi thay đổi vào dữ liệu vector và tính lại vùng ảnh hưởng. Nhấn Esc để hủy khi đang kéo.
- **Đồ thị** hỗ trợ đồ thị có hướng, trọng số, cạnh song song, khuyên, đỉnh cô lập, màu đỉnh và cạnh, khóa đỉnh, bố cục tự do và xếp cây theo gốc. Mỗi dòng trong danh sách cạnh có dạng `u`, `u v` hoặc `u v w`. Giới hạn 100 đỉnh, 400 cạnh.
- **Chia đôi** đặt hai công cụ cạnh nhau. Kéo vạch giữa để chia lại diện tích hoặc nhấp đúp để chia đều. Hai tab riêng và chế độ chia đôi dùng chung nội dung.
- **Dữ liệu** được lưu vào `%LOCALAPPDATA%\OnlyNho\Preview2\workspace.json`. Phiên bản 3.1.1 tiếp tục dùng bản nháp đã lưu ở Preview 2. Để chuyển bảng cũ, hãy lưu `.mambo-board` ở bản cũ rồi mở trong bản mới. Lịch sử hoàn tác tối đa 512 bước trong phiên. Bản nháp không lưu lịch sử.
- **Cập nhật** thủ công.

Bảng mới dùng đuôi `.onlynho-board`. OnlyNho vẫn đọc `.mambo-board` và sao chép bản nháp Preview 2 cũ khi chưa có bản nháp riêng.

## Phím tắt

| Phím hoặc thao tác | Tác dụng |
|---|---|
| F1 | Xem phím tắt |
| F11 | Bật hoặc tắt toàn màn hình, ẩn các thanh phía trên và giữ thanh dưới |
| Shift + 1, 2, 3, 4 | Bút, tẩy, chọn, chữ |
| Shift + lăn chuột | Chọn nhanh công cụ. Thả Shift ở biểu tượng bảng để nhập số hàng và số cột (1–50), Enter để chèn hoặc Esc để hủy. |
| Ctrl + dấu cộng hoặc trừ, Ctrl + lăn chuột | Đổi cỡ bút hoặc tẩy |
| Giữ Shift khi vẽ, tẩy hoặc kéo góc | Kẻ thẳng, xóa cả nét hoặc giữ tỷ lệ |
| Lăn chuột, kéo bằng chuột giữa | Zoom theo con trỏ, di chuyển khung nhìn |
| Ctrl + (+) trong công cụ Chọn | Bật hoặc tắt chọn nhiều đối tượng |
| Ctrl + nhấp | Thêm hoặc bỏ một đối tượng khỏi nhóm đang chọn |
| Ctrl + A, C, X, V | Chọn tất cả, sao chép, cắt, dán |
| Ctrl + Z, Ctrl + Y hoặc Ctrl + Shift + Z | Hoàn tác và làm lại |
| Ctrl + O, Ctrl + S, Ctrl + Shift + S | Mở bảng hoặc ảnh, lưu bảng, xuất PNG nền trong suốt |
| Ctrl + M trong ô chữ | Mở hoặc đóng bảng ký hiệu toán học |
| Tab trong ô chữ | Đổi lệnh thành ký hiệu hoặc chèn bốn dấu cách |
| Ctrl + Enter, Esc khi nhập chữ | Lưu chữ hoặc hủy |
| Tab hoặc Shift + Tab khi vùng đồ thị có tiêu điểm | Chọn đỉnh hoặc cạnh tiếp theo, trước đó |
| Di chuyển trong đồ thị | Kéo trái trên nền trống để chọn vùng, kéo trực tiếp một đỉnh để di chuyển đỉnh đó. Kéo chuột giữa để di chuyển khung nhìn. |
| Con trỏ trong đồ thị | Kéo chuột trái để chọn các đỉnh có tâm và cạnh có điểm giữa nằm trong khung. Giữ Ctrl để chọn thêm, Esc để hủy, kéo chuột giữa để di chuyển vùng nhìn. |
| Shift + lăn chuột trong đồ thị | Xem trước công cụ, thả Shift để chọn hoặc nhấn Esc để hủy. |
| Ctrl + nhấp trái trong đồ thị | Thêm hoặc bỏ một đỉnh, cạnh khỏi vùng chọn |
| Ctrl + A trong đồ thị | Chọn toàn bộ đỉnh và cạnh |
| Ctrl + Shift + A trong đồ thị | Chọn mọi đỉnh |
| Ctrl + Tab + A trong đồ thị | Giữ Ctrl và Tab rồi nhấn A để chọn mọi cạnh |
| L | Khóa các đỉnh đang chọn, hoặc mở khóa nếu tất cả đã khóa |
| Nhấp đúp một đỉnh | Đảo trạng thái khóa của đỉnh đó |
| Delete trong đồ thị | Xóa các đỉnh, cạnh đang chọn và các cạnh nối với đỉnh bị xóa |
| Delete hoặc Backspace | Xóa vùng chọn ở công cụ đang dùng |

Trong đồ thị, dùng bảng màu để tô toàn bộ phần đang chọn. Bạn có thể mở bảng màu và danh sách cạnh cùng lúc, rồi đóng riêng từng bảng. Khi bật toàn màn hình bằng **F11**, cả hai nút nằm ở thanh dưới của đồ thị. Hai nút khóa và mở khóa áp dụng cho các đỉnh được chọn. Khi không chọn đỉnh nào, cả hai nút áp dụng cho mọi đỉnh. **Xếp dạng cây** giữ danh sách cạnh mở để bạn thử các gốc khác nhau. Nhấn Esc để đóng bảng và bỏ chọn.

## Dựng lại và kiểm thử

### Linux x86-64

Từ thư mục gốc dự án, chạy `bash native/linux/build.sh` trên Linux x86-64 với .NET SDK 10. Cần Python 3, Xvfb, xauth, xwininfo, libXtst và các thư viện desktop kể trên. Trên Debian hoặc Ubuntu, các công cụ X11 nằm trong các gói `xvfb`, `xauth`, `x11-utils` và `libxtst6`.

Script chạy bộ kiểm tra chung, các ca Linux và phép đo đồ thị. Sau đó nó dựng bản độc lập và dùng X11 ảo tắt GLX để thử vẽ, lưu nháp, sao chép, dán và Shift + cuộn trong đồ thị. Khi thành công, bộ cài `.run`, bản di động `.tar.gz` và mã SHA-256 nằm trong `native/artifacts`. Nhật ký đo nằm tại `native/artifacts/linux-tests`. Có thể chạy riêng `bash native/linux/smoke.sh /đường/dẫn/OnlyNho` với tệp đã giải nén.

### Windows x64

Từ thư mục chứa `native` và `branding`, dùng .NET SDK 10. Bộ thử cần tệp mẫu `branding/preview/whiteboard.mambo-board` đã kèm trong gói mã nguồn. Trên Linux cần thư viện fontconfig và phông chữ hệ thống. Lần khôi phục gói đầu tiên cần truy cập NuGet.

```sh
dotnet restore native/Tests/Tests.csproj
dotnet run -c Release --project native/Tests/Tests.csproj --no-restore -- native/artifacts/tests
dotnet restore native/OnlyNho/OnlyNho.csproj -r win-x64
dotnet publish native/OnlyNho/OnlyNho.csproj -c Release -r win-x64 --self-contained true --no-restore -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o native/artifacts/win-x64
```

Chỉ đóng gói sau khi bộ thử in `PASS`. Lệnh đóng gói cục bộ tạo tệp `native/artifacts/win-x64/OnlyNho.exe`. Bộ thử chạy Avalonia Headless với bộ vẽ Skia thật, xuất ảnh minh chứng và đo riêng thời gian dựng hình trên CPU. Bài đo bút di chuyển và tẩy dùng cùng vùng vẽ 1440 × 848, tính cả xử lý sự kiện chuột mô phỏng và dựng ảnh Skia. Bộ thử cũng kiểm tra tẩy trên 10.000 nét và 200 nét giao nhau. Các số đo này không bao gồm độ trễ thiết bị nhập, trình điều khiển GPU, bộ ghép hình của Windows hoặc màn hình.

### Đo hiệu năng đồ thị

Chạy `dotnet run -c Release --project native/Tests --no-restore -- native/artifacts/tests --graph-bench` để đo riêng thời gian chụp trạng thái và vẽ bằng Skia trên CPU ở 1440 × 848. Mỗi tình huống có 24 khung làm nóng và 180 khung đo. Các tình huống gồm kéo vùng nhìn của đồ thị mẫu, kéo vùng nhìn của đồ thị 100 đỉnh và 400 cạnh, thay đổi vị trí một đỉnh cập nhật bố cục tự do và kéo một đỉnh khi mô phỏng đang chạy. Bài đo không bao gồm sự kiện chuột hoặc thời gian hiển thị trên màn hình.

### Bộ cài Windows

Sau khi tạo `native/artifacts/win-x64/OnlyNho.exe`, dùng Bash, MinGW-w64 với G++ hỗ trợ C++17 và NSIS 3.11 trở lên có đích `amd64-unicode`.

```sh
bash native/installer/build.sh
```

Lệnh này biên dịch giao diện Win32 vào `native/artifacts/installer/OnlyNhoUI.dll` và nhúng nó vào `native/artifacts/OnlyNho-Setup-3.1.1-Win64.exe`. Người dùng chỉ cần tệp bộ cài. Nếu trình biên dịch có tên khác, đặt biến môi trường `CXX`. Có thể truyền `-DAPP=...` và `-DOUTPUT=...` với đường dẫn tuyệt đối để chọn tệp đầu vào và đầu ra.

Để thử song song với bản chính, dùng `-DPREVIEW` cùng tệp ứng dụng thử nghiệm có thư mục bản nháp riêng. Tùy chọn này đổi tên thư mục chương trình, lối tắt và mục gỡ cài đặt thành `OnlyNho Graph Preview`. Nó không thay đổi cách tệp ứng dụng lưu dữ liệu.

Khi cài lại, chọn **Đổi thư mục** rồi **Chuyển và cài** để chuyển cả các tệp và thư mục con trong thư mục ứng dụng đã đăng ký. Bản nháp vẫn nằm trong hồ sơ Windows. Nếu có tệp trùng tên, tệp bị khóa hoặc liên kết thư mục, bộ cài giữ chúng tại vị trí cũ và nhắc bạn kiểm tra. Chỉ gỡ thư mục cũ khi đã trống.

Khi kiểm thử, dùng **Tab** và **Shift + Tab** để chuyển giữa các nút, **Space** để bật tắt lối tắt và **Esc** để hủy trước khi cài. Kiểm tra cả cài lại khi có và không có lối tắt. Bộ cài và trình gỡ hỗ trợ `/S` để chạy không hiện cửa sổ. Sau khi gỡ, hãy kiểm tra lối tắt đã biến mất và bản nháp vẫn còn.

Logo OnlyNho dùng ảnh chùm nho do chủ dự án cung cấp. Xem giấy phép thành phần tại `native/OnlyNho/Assets/Notices.txt` hoặc trong Cài đặt.
