# MamboOJ Utilities 2.0.0 Preview 1

Ứng dụng Windows x64 dựng lại từ giao diện và quy tắc hoạt động của MamboOJ Utilities tại commit `47d2d02`. Bản này dùng Avalonia 11.3.18, SkiaSharp 2.88.9 và .NET 10. Giao diện chạy trực tiếp trên desktop. Không cần WebView2, trình duyệt, máy chủ HTTP hoặc bộ runtime .NET cài riêng khi dùng bản EXE đã đóng gói.

## Dùng thử

Chạy tệp EXE trên Windows 10/11 x64. Đây là bản thử nghiệm chưa ký Authenticode. Một số thư viện native được .NET tự giải nén vào thư mục tạm khi chạy lần đầu.

- **Whiteboard** có bút, đường thẳng, tẩy tròn hoặc vuông, chọn từng phần sau khi tẩy, kéo, đổi kích thước, xoay, lật, chữ nhiều màu, ảnh và bảng. Nét vẽ dùng đường cong vector. Bảng lớn giữ một lớp hình ở đúng độ phân giải hiện tại. Khi zoom, đổi DPI hoặc kết thúc kéo, ứng dụng dựng lại từ vector.
- **Graph Editor** hỗ trợ đồ thị có hướng, trọng số, cạnh song song, khuyên, đỉnh cô lập, màu đỉnh và cạnh, khóa đỉnh, bố cục tự do và xếp cây theo gốc. Mỗi dòng trong danh sách cạnh có dạng `u`, `u v` hoặc `u v w`. Giới hạn 100 đỉnh, 400 cạnh.
- **Không gian tiện ích** đặt hai công cụ cạnh nhau. Kéo vạch giữa để chia lại diện tích. Hai tab riêng và chế độ chia đôi dùng chung nội dung.
- **Dữ liệu** được lưu vào `%LOCALAPPDATA%\MamboOJ\UtilitiesNative\workspace.json`. Bản thử nghiệm giữ bản nháp riêng. Để chuyển bảng cũ, hãy lưu `.mambo-board` ở bản cũ rồi mở trong bản mới. Lịch sử hoàn tác tối đa 512 bước trong phiên. Bản nháp không lưu lịch sử.
- **Cập nhật** chỉ truy vấn phiên bản công khai khi bấm nút trong Cài đặt. Không tự động tải hoặc thay thế chương trình bằng bản dùng WebView2. Việc cài bản thử nghiệm khác được thực hiện thủ công.

## Phím tắt

| Phím hoặc thao tác | Tác dụng |
|---|---|
| Shift + 1, 2, 3, 4 | Bút, tẩy, chọn, chữ |
| Shift + lăn chuột | Chọn nhanh công cụ, thả Shift để áp dụng |
| Ctrl + dấu cộng hoặc trừ, Ctrl + lăn chuột | Đổi cỡ bút hoặc tẩy |
| Giữ Shift khi vẽ, tẩy hoặc kéo góc | Kẻ thẳng, xóa cả nét hoặc giữ tỷ lệ |
| Lăn chuột, kéo bằng chuột giữa | Zoom theo con trỏ, di chuyển khung nhìn |
| Ctrl + A, C, X, V | Chọn tất cả, sao chép, cắt, dán |
| Ctrl + Z, Ctrl + Y hoặc Ctrl + Shift + Z | Hoàn tác và làm lại |
| Ctrl + O, Ctrl + S, Ctrl + Shift + S | Mở bảng hoặc ảnh, lưu bảng, xuất PNG nền trong suốt |
| Ctrl + Enter, Esc khi nhập chữ | Lưu chữ hoặc hủy |
| Tab hoặc Shift + Tab khi vùng đồ thị có tiêu điểm | Chọn đỉnh hoặc cạnh tiếp theo, trước đó |
| L hoặc nhấp đúp một đỉnh | Khóa, mở khóa |
| Delete hoặc Backspace | Xóa vùng chọn ở công cụ đang dùng |

## Dựng lại và kiểm thử

Từ thư mục chứa `native` và `branding`, dùng .NET SDK 10. Bộ thử cần tệp mẫu `branding/preview/whiteboard.mambo-board` đã kèm trong gói mã nguồn. Trên Linux cần thư viện fontconfig và phông chữ hệ thống. Lần khôi phục gói đầu tiên cần truy cập NuGet.

```sh
dotnet restore native/Tests/Tests.csproj
dotnet run -c Release --project native/Tests/Tests.csproj --no-restore -- native/artifacts/tests
dotnet restore native/Mambo/Mambo.csproj -r win-x64
dotnet publish native/Mambo/Mambo.csproj -c Release -r win-x64 --self-contained true --no-restore -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o native/artifacts/win-x64
```

Chỉ đóng gói khi bộ thử in `PASS`. Kết quả là `native/artifacts/win-x64/MamboOJ-Utilities.exe`. Bộ thử chạy Avalonia Headless với bộ vẽ Skia thật, xuất ảnh minh chứng và đo riêng thời gian dựng hình trên CPU. Các số đo này không bao gồm độ trễ thiết bị nhập, trình điều khiển GPU, bộ ghép hình của Windows hoặc màn hình.

Các biểu tượng và ảnh thương hiệu lấy từ kho MamboOJ. Giấy phép thành phần đi kèm nằm trong `native/Mambo/Assets/Notices.txt` và mục Tùy chọn trong ứng dụng.
