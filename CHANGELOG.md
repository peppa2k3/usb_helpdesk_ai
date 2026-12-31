# USB Helpdesk AI

## 1.5.0

- Chẩn đoán không cần AI mặc định, chọn triệu chứng và giờ máy, hiển thị năm nhóm sự kiện ưu tiên cùng các kiểm tra liên quan.
- Kiểm tra endpoint, lấy danh sách model, xác minh gói offline và tùy chọn giữ model trong hai phút rỗi.
- Tạo USB Lite hoặc Offline từ nguồn được IT duyệt, không chép dữ liệu vận hành.
- Ghi chú theo ca, báo cáo chia sẻ mặc định, kho SQLite theo mã đơn vị, phân trang, sao lưu và khôi phục không ghi đè.
- Giới hạn chờ từng probe và kiểm thử bổ sung cho gói Windows.

## 1.4.1

- Ưu tiên nhóm sự kiện quan trọng, giữ mức độ và khoảng thời gian. Mã hóa tên nguồn riêng thành bí danh trong dữ liệu AI.
- Giữ nguyên ca nếu quét lại bị hủy hoặc thất bại. Chuẩn hóa URL và tách cấu hình theo nhà cung cấp trong RAM.
- Chặn khởi chạy offline nếu SHA-256, thành phần hoặc kiến trúc không khớp gói đã được IT xác nhận.

## 1.4.0

- Tra cứu 22 hướng dẫn offline, tìm kiếm không dấu và đối chiếu theo kênh, nguồn, mã sự kiện.
- Lưu, sửa, xóa ca thành công trong SQLite trên USB. Có kiểm tra thay đổi đồng thời và xác nhận xóa.
- Chỉ đính kèm một mục do người dùng chọn cho lần phân tích hoặc hỏi AI kế tiếp. Bổ sung kiểm thử SQLite trên Windows.

## 1.3.0

- Quét tuần tự chín mục có tiến độ và hủy. Thêm CPU/RAM, SMART, driver, Windows Update và dịch vụ.
- Xếp mục cần xem trước, phân biệt dữ liệu không có, đồng bộ trạng thái vào báo cáo và tóm tắt AI.
- Mở rộng kiểm thử khởi động Windows và kiểm thử xử lý số liệu, hủy, giới hạn dữ liệu gửi AI.

## 1.2.0

- Hỏi đáp bằng tiếng Việt hoặc tiếng Anh dựa trên dữ liệu của lần quét hiện tại. Có thể kèm hai lượt gần nhất.
- Xem nội dung trước mỗi lần gửi qua HTTPS. Chat chỉ giữ trong phiên, báo cáo chỉ lưu phân tích tổng quan cùng dữ liệu chẩn đoán.
- Tên gói có phiên bản và mã commit. BUILD.txt xác định nguồn build. Bổ sung kiểm thử chat và xóa dữ liệu giữa các ca.

## 1.1.0

- Thêm bốn kiểm tra chỉ đọc về ổ đĩa, thiết bị, mạng và tệp dump. AI đề xuất bước kiểm tra, người dùng quyết định chạy.
- Thêm kiểm thử khởi động trên Windows.

## 1.0.0

- Quét System và Application, phân nhóm sự kiện, AI qua API hoặc llama.cpp và xuất báo cáo HTML/JSON.
