# Quản lý phiên bản theo nhánh kế tiếp

Mỗi nhánh tính năng phát triển từ commit cuối đã kiểm tra của nhánh ngay trước. main dành cho phiên bản được người dùng duyệt. Không tự merge hoặc tự gắn tag.

| Phiên bản | Nhánh | Điểm xuất phát | So sánh khi review |
| --- | --- | --- | --- |
| 1.0.0 | main | d6af208 | Bản gốc |
| 1.1.0 | feature/v1.1-diagnostics | d6af208 | [main → 1.1](https://github.com/peppa2k3/usb_helpdesk_ai/compare/main...feature/v1.1-diagnostics) |
| 1.2.0 | feature/v1.2-case-chat | 5e96a2c | [1.1 → 1.2](https://github.com/peppa2k3/usb_helpdesk_ai/compare/feature/v1.1-diagnostics...feature/v1.2-case-chat) |
| 1.3.0 | feature/v1.3-deep-scan | d20009bf | [1.2 → 1.3](https://github.com/peppa2k3/usb_helpdesk_ai/compare/feature/v1.2-case-chat...feature/v1.3-deep-scan) |
| 1.4.0 | feature/v1.4-knowledge-base | cf4c3414 | [1.3 → 1.4](https://github.com/peppa2k3/usb_helpdesk_ai/compare/feature/v1.3-deep-scan...feature/v1.4-knowledge-base) |
| 1.4.1 | hotfix/v1.4-stability | 41551a8e | [1.4 → 1.4.1](https://github.com/peppa2k3/usb_helpdesk_ai/compare/feature/v1.4-knowledge-base...hotfix/v1.4-stability) |
| 1.5.0 | feature/v1.5-usb-ready | 35004329 | [1.4.1 → 1.5](https://github.com/peppa2k3/usb_helpdesk_ai/compare/hotfix/v1.4-stability...feature/v1.5-usb-ready) |

Duyệt lần lượt 1.4.0 → 1.4.1 → 1.5.0. Không merge nhánh sau ngược vào nhánh trước khi review.

Duyệt 1.4 sau khi 1.3 đã vào main. Kho ca trên USB được lưu riêng, không đưa vào Git hoặc artifact.

Chỉ duyệt 1.3 vào main sau khi đã nhận 1.2. Nếu 1.2 có sửa đổi, đồng bộ sang 1.3 và kiểm thử lại.

## Duyệt từng bản

1. Kiểm tra gói của đúng SHA. Nếu dùng draft PR, đặt base của bản sau là nhánh ngay trước. Chỉ dùng PR này để review khi base chưa phải main.
2. Khi 1.1 đạt, merge PR 1.1 vào main bằng **Create a merge commit** để giữ quan hệ tổ tiên. Squash hoặc rebase tạo commit mới khiến GitHub có thể hiển thị lại thay đổi cũ trong PR sau.
3. Chuyển base của PR 1.2 sang main trước khi xóa nhánh 1.1, hoặc [tạo PR 1.2 vào main](https://github.com/peppa2k3/usb_helpdesk_ai/compare/main...feature/v1.2-case-chat) lúc đó. Xem lại Files changed. Nếu main có sửa đổi mới, merge main vào nhánh 1.2, xử lý xung đột và kiểm thử lại. Khi đạt mới merge 1.2.
4. Nếu 1.1 cần sửa trong lúc đang thử 1.2, sửa trên 1.1 rồi merge 1.1 vào 1.2 và test lại cả hai. Nếu bỏ 1.1, tách các thay đổi độc lập của 1.2 sang nhánh mới từ main và kiểm tra phụ thuộc trước khi duyệt.
5. Sau khi build của main đạt, có thể đánh dấu commit phát hành trên main bằng tag vX.Y.Z. Không di chuyển tag đã phát hành.

## Quy ước tiếp theo

- Tính năng mới tăng MINOR, sửa lỗi đã phát hành tăng PATCH, thay đổi phá vỡ tương thích tăng MAJOR. Dùng feature/vX.Y-ten-ngan cho tính năng và hotfix/vX.Y-ten-ngan từ main cho lỗi bản ổn định.
- Sửa Version trong src/Start.csproj và cập nhật CHANGELOG.md. Trong cùng phiên bản thử nghiệm dùng SHA để phân biệt build. Không cần tăng PATCH cho từng lần thử.
- Workflow build cho main, feature/v* và hotfix/v*. Kiểm tra số phiên bản với tên nhánh, chạy kiểm thử, publish, mở ứng dụng trên Windows rồi tải gói lên Actions. Khi báo lỗi đính kèm nội dung BUILD.txt và mô tả đã ẩn thông tin riêng tư.
