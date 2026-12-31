# USB Helpdesk AI 1.4.1

Tiện ích WPF cho Windows 10/11 x64. Mở Start.exe để đọc log trên máy được phép hỗ trợ. Không cài dịch vụ, không tự sửa lỗi, không chạy lệnh từ AI.

## V1.4.1 · Ổn định chẩn đoán

Bản sửa từ V1.4.0 giữ ca cũ khi hủy hoặc không đọc được cả hai kênh. Các sự kiện được gom không phân biệt chữ hoa của nguồn. Cấp độ là mức cao nhất của nhóm, Record là bản ghi mới nhất. Nhóm quan trọng được xếp trước khi lấy 20 nhóm gửi AI. Other-01, Other-02 chỉ có ý nghĩa trong lần quét hiện tại.

Không chạy engine nếu chưa xác minh gói. Trên máy chuẩn bị tin cậy, kiểm tra nguồn, checksum, giấy phép engine, DLL và GGUF trước khi tạo manifest. Đặt tệp trực tiếp vào engine và models. Chạy PowerShell từ thư mục chứa Start.exe với lệnh **./Prepare-Offline.ps1 -RuntimeVersion bXXXX** (thay bằng phiên bản thật). Giữ mã SHA-256 trả về ở nơi riêng do IT quản lý. Mỗi phiên, nhập mã này vào ô Offline. Không dùng mã do USB tự cung cấp. Thay tệp phải chuẩn bị lại gói. Manifest xác nhận tính toàn vẹn so với mã IT cấp, không chứng thực nhà phát hành.

## V1.4.0 · Tra cứu và lưu ca trên USB

Chọn **Tra cứu** sau khi mở Start.exe. Nếu có số bên cạnh tên tab, đó là số hướng dẫn và ca trùng sự kiện. Không cần Internet, API key hay model để sử dụng kho.

1. Tìm theo Event ID như 41 hoặc 153, mã BSOD như 0x9F, mã Windows như 0x80070005, hoặc cụm từ tiếng Việt không dấu như “tat may”. Có 16 mục sự kiện, 3 mã BSOD và 3 mã Windows bằng tiếng Việt và tiếng Anh. Mã BSOD cần nhập thủ công nếu chưa có trong ghi chú.
2. Chọn **Khớp log hiện tại** để so kênh, nguồn và Event ID. Chọn thêm **Ca đã lưu** để chỉ xem các ca trước. Khớp sự kiện không chứng minh cùng nguyên nhân. Hai bộ lọc kết hợp theo điều kiện AND.
3. Sau khi xác minh cách khắc phục, chọn **+ Lưu ca**, nhập triệu chứng, nguyên nhân và cách xử lý thành công. Có thể liên kết một sự kiện của lần quét hiện tại. Ca không liên kết vẫn tìm được bằng từ khóa. Chỉ các ca do người dùng nhập mới sửa hoặc xóa được.
4. Muốn AI xét một mục, chọn **Kèm lần hỏi AI tới**, xem phần Reference trong Dữ liệu gửi AI rồi chọn Phân tích AI hoặc Hỏi AI. Chỉ tiêu đề và nội dung mục được chọn được thêm vào yêu cầu. Lựa chọn hết hiệu lực sau một lần thử, kể cả khi từ chối gửi, lỗi hoặc hủy. AUTO có thể dùng cùng yêu cầu cho model trên USB. Có thể bỏ đính kèm trước khi hỏi.
5. Kiểm tra lại nội dung AI trả lời trước khi chia sẻ. Báo cáo không chép cả kho ca, nhưng phần nhận định AI hoặc lượt chat được gửi tiếp có thể nhắc lại thông tin trong tài liệu đã chọn.

### Giữ dữ liệu khi đổi bản

- Lần đầu lưu ca sẽ tạo knowledge/cases.db cạnh Start.exe. Tệp SQLite không được mã hóa. Tránh dữ liệu nhận dạng khách hàng, mật khẩu, khóa API hoặc nội dung log thô. Chỉ dùng USB được phép và lưu giữ theo quy định nội bộ.
- Khi nâng cấp, đóng mọi cửa sổ ứng dụng, sao lưu thư mục knowledge, giải nén bản mới vào thư mục riêng rồi chép knowledge sang. Không chép đè lên kho khác. Giữ lại cả engine và models nếu đang dùng AI offline. Bản build không chứa kho ca của người dùng.
- USB chỉ đọc vẫn tra cứu được tài liệu cài sẵn. Nếu kho lỗi hoặc đang bị khóa, giữ bản gốc và dùng Tải lại sau khi kiểm tra quyền đọc. Không tải cases.db lên GitHub. Nếu dùng chung USB giữa nhiều người, bấm Tải lại trước khi sửa ca.
- Trên Windows, app sử dụng winsqlite3 của hệ điều hành. Test trên Linux dùng libsqlite3.so.0. GitHub Actions kiểm tra cả việc tạo và đọc kho tạm khi chạy Start.exe.

Tài liệu tham khảo cho mã lỗi trên Microsoft Learn gồm [Win32](https://learn.microsoft.com/windows/win32/debug/system-error-codes--0-499-), [0x7B](https://learn.microsoft.com/windows-hardware/drivers/debugger/bug-check-0x7b--inaccessible-boot-device), [0x9F](https://learn.microsoft.com/windows-hardware/drivers/debugger/bug-check-0x9f--driver-power-state-failure) và [0x124](https://learn.microsoft.com/windows-hardware/drivers/debugger/bug-check-0x124---whea-uncorrectable-error).

## Quét sâu từ V1.3

Giải nén vào thư mục mới. Mở Start.exe, chờ đọc log rồi chọn **Quét sâu · 9 mục** hoặc chọn một mục và nhấn **Kiểm tra bổ sung**. Không cần mạng, API key hoặc model để quét. Tab Bổ sung xếp mục cần xem lên đầu. Mở từng mục để đọc số liệu và thời gian UTC. Kết quả “Đã đọc” chỉ xác nhận đã lấy được dữ liệu.

| Mục mới | Cách đọc kết quả |
| --- | --- |
| CPU và RAM | CPU lấy mẫu khoảng một giây và RAM tại thời điểm quét. Từ 90% thì gợi ý kiểm tra lại lúc máy chậm. Không kiểm tra lỗi vật lý RAM. |
| SMART và độ tin cậy | Đọc PredictFailure và các bộ đếm Windows hỗ trợ. Mỗi nguồn có số bản ghi riêng, có thể trùng ổ. Cần xem nếu có dự báo lỗi, độ hao mòn từ 100% hoặc lỗi đọc/ghi không sửa được. Dấu ? và N/A biểu thị thiếu số liệu. |
| Driver | Tên, nhà cung cấp, phiên bản và IsSigned từ WMI. False là dấu hiệu cần xác minh, chưa kết luận nguyên nhân. Không tự tải hoặc thay driver. |
| Windows Update | Tối đa 200 sự kiện cài đặt ID 19 và 20 từ System trong 30 ngày, độc lập khoảng quét log ban đầu. Có thể có lần thử lại. Không gửi truy vấn ra máy chủ cập nhật. |
| Dịch vụ | Dịch vụ khởi động tự động chưa chạy. Cần xem nếu Stopped kèm mã thoát khác 0 và 1077. Không khởi động lại dịch vụ. |

**Thử trước khi dùng cho ca thật**

1. Chạy với quyền thường. So CPU và RAM với Task Manager, mã thoát với Services và Event Viewer. SMART có thể bị giới hạn bởi driver, máy ảo hoặc quyền đọc.
2. Hủy trong lúc quét. Kết quả trước đó được giữ nguyên, việc hủy có thể đợi truy vấn WMI kết thúc. Quét lại thành công sẽ xóa lịch sử chat cũ.
3. Kiểm tra Dữ liệu gửi AI trước khi phân tích. Phần tóm tắt chỉ gồm các chỉ số và trạng thái. Báo cáo HTML/JSON lưu cả tên driver, dịch vụ và thông tin chi tiết tại máy, nên cần bảo quản nội bộ.
4. Dùng BUILD.txt khi báo lỗi. Nhánh thử nghiệm hotfix/v1.4-stability kế thừa feature/v1.4-knowledge-base.

## Hỏi đáp từ V1.2

[Xem thay đổi](CHANGELOG.md) · [Thứ tự review và merge](VERSIONING.md)

1. Mở BUILD.txt để kiểm tra phiên bản và commit. Giải nén riêng từng bản. Chọn endpoint và model hoặc chuẩn bị engine và models như bên dưới.
2. Mở tab **Hỏi AI** sau khi quét và thử hỏi “Sự kiện nào gần nhất có thể liên quan đến lúc máy treo?”. Có thể hỏi trực tiếp hoặc bấm Phân tích AI trước.
3. Với câu tiếp theo, chọn **Kèm 2 lượt gần nhất** nếu cần. Kiểm tra hộp xác nhận khi dùng API. Phần Previous chỉ giữ tối đa 180 ký tự mỗi câu hỏi và 450 ký tự mỗi câu trả lời. Tùy chọn này mặc định tắt. Lịch sử có thể chứa dữ liệu từ model khác. Đừng nhập khóa, tên khách hàng hoặc nội dung nhạy cảm. AUTO chuyển sang offline nếu từ chối gửi.
4. Thử Xóa chat, Quét lại, đổi ngôn ngữ hoặc chạy kiểm tra bổ sung. Mỗi thao tác này xóa hội thoại và nhận định cũ. Chat giữ tối đa 10 lượt trong RAM. Chỉ phần Phân tích AI tổng quan gần nhất được xuất cùng dữ liệu chẩn đoán. Câu hỏi và trả lời chat không nằm trong báo cáo.
5. Thử từ chối gửi trong ONLINE, ngắt mạng khi dùng OFFLINE và xuất HTML/JSON. Khi chạy offline ứng dụng nạp lại model mỗi lượt nên có thể chậm. Kiểm thử tự động dùng API giả lập.

## Kiểm tra bổ sung từ V1.1

Chọn lần build đúng nhánh trong Actions. Giải nén vào thư mục mới để giữ nguyên các bản trước.

- Chạy được cả chín mục **Kiểm tra bổ sung** mà không cần API hoặc model. Mở tab Bổ sung để xem kết quả. Quét lại hoặc đổi ngôn ngữ sẽ xóa các kết quả cũ.
- Ổ đĩa đọc HealthStatus do Windows Storage báo cáo cho các ổ vật lý nhìn thấy, có thể bao gồm USB. Unknown hoặc Unavailable nghĩa là thiếu dữ liệu. Đây không phải phép đo SMART chuyên sâu.
- Thiết bị liệt kê mã ConfigManagerErrorCode khác 0. Kiểm tra lại bằng Device Manager. Thiết bị bị tắt chủ động cũng có thể xuất hiện.
- Mạng đếm adapter đang hoạt động, cấu hình DNS và gateway, có thể gồm adapter ảo. Không gửi gói tin kiểm tra Internet.
- Màn hình xanh đếm tệp trong Windows/Minidump và MEMORY.DMP ở vị trí mặc định, hiển thị tối đa 10 tệp mới nhất. Không mở nội dung dump. Không có tệp vẫn có thể từng xảy ra BSOD.
- Sau khi phân tích, nếu AI trả về mã đề xuất hợp lệ ở dòng cuối thì ứng dụng chọn sẵn một mục. Chỉ khi bạn nhấn nút kiểm tra thì module mới chạy. Kết quả mới xóa nhận định cũ. Xem tab Dữ liệu gửi AI trước khi phân tích lại. Lần gửi tiếp theo vẫn cần xác nhận.
- So sánh tab Bổ sung với Dữ liệu gửi AI. Tên thiết bị, adapter và tệp dump chỉ có ở phần chi tiết tại máy và báo cáo đã xuất. Báo cáo cần được giữ kín. Khi gặp Unavailable, kiểm tra quyền và hỗ trợ của Windows. Quá trình hủy có thể phải chờ truy vấn WMI trả về.
- Khi test, xuất cả HTML và JSON sau khi quét sâu. Kiểm tra lại khi ngắt mạng và khi không có model. Ghi lại bản Windows, tình huống và mã lỗi đã ẩn thông tin cá nhân nếu báo lỗi trên repo công khai.

## Lấy bộ chạy

- Vào [Actions](https://github.com/peppa2k3/usb_helpdesk_ai/actions), chọn lần chạy Windows portable thành công, tải artifact USB-Helpdesk-AI-v1.4.1-win-x64-… khi đã đăng nhập GitHub. Giải nén **toàn bộ** vào thư mục riêng trên USB. Giữ nguyên DLL cạnh Start.exe.
- Hoặc tải [mã nguồn ZIP](https://github.com/peppa2k3/usb_helpdesk_ai/archive/refs/heads/hotfix/v1.4-stability.zip), giải nén trên máy build Windows có .NET SDK 10 x64. Mở PowerShell ở thư mục chứa build.ps1, chạy ./build.ps1 và chép toàn bộ nội dung out lên USB. Đổi tên out cũ trước khi build lại. Máy khách không cần SDK.
- Nếu chính sách chặn script, có thể dùng trực tiếp hai lệnh dưới đây từ thư mục dự án và tự tạo thư mục engine, models trong out. Chỉ dùng thư mục đích mới.

~~~powershell
dotnet run --project tests -c Release
dotnet publish src -c Release -r win-x64 --self-contained true -o out -p:DebugType=None
~~~

## Quy trình một ca hỗ trợ

1. Cắm USB, mở Start.exe bằng tài khoản thường. Xem System và Application trong 24 giờ qua. Chọn 6, 24, 72 hoặc 168 giờ rồi nhấn Quét lại. Khi đổi ngôn ngữ ứng dụng quét lại và xóa kết quả AI cũ. Xuất báo cáo trước nếu cần giữ lại.
2. Mỗi kênh lấy tối đa 500 sự kiện Critical, Error, Warning mới nhất. Ứng dụng gom theo kênh, nguồn và ID, hiển thị giờ UTC gần nhất, số lần và gợi ý. Đối chiếu với thời điểm người dùng gặp lỗi. Nếu báo thiếu quyền, nhờ quản trị viên cấp quyền đọc log phù hợp. Không chạy USB chưa xác minh với quyền quản trị.
3. Kiểm tra tab Dữ liệu gửi AI. Chỉ tối đa 20 nhóm gần nhất, thời gian, dung lượng trống, trạng thái thu thập và ngôn ngữ được đưa vào phần dữ liệu chẩn đoán. Nguồn ngoài danh sách cho phép đổi thành other. Không lấy nội dung thông báo, tên máy, tên tài khoản hay log Security. Giá trị -1 là không đọc được.
4. Chọn chế độ và nhấn Phân tích AI. Xác minh kết luận trong Event Viewer. Ví dụ Kernel-Power 41 chỉ ghi nhận tắt máy bất thường.
5. Xuất HTML hoặc JSON qua hộp thoại lưu. Báo cáo có tên nguồn đầy đủ và nhận định AI, cần lưu trữ theo chính sách công ty. Đóng ứng dụng trước khi tháo USB.

## Cấu hình AI

| Chế độ | Hành vi |
| --- | --- |
| AUTO | Để trống Model ID để chạy USB. Nếu có model, thử endpoint đã chọn sau khi xác nhận. Từ chối hoặc lỗi gọi API sẽ chuyển sang USB. URL sai cần sửa trước. |
| ONLINE | Chọn OpenAI, Gemini, Grok hoặc Custom. Nhập Model ID hỗ trợ Chat Completions và API key của nhà cung cấp. |
| LAN | Nhập Base URL HTTPS của máy chủ nội bộ đã được duyệt, ví dụ https://ai.example.internal/v1, Model ID và key nếu cần. Cần chứng chỉ được máy tin cậy. Người vận hành kiểm tra URL thuộc LAN. |
| OFFLINE | Chỉ chạy model trên máy khách. Không cần Internet, tài khoản hay API key của nhà cung cấp. |

Giao thức POST Base URL + /chat/completions, Bearer, messages system/user, phản hồi choices[0].message.content. Một số model chỉ hỗ trợ API khác. Chấp nhận cả đường dẫn đầy đủ tới chat/completions. Không tự chuyển sang nhà cung cấp bên ngoài khác. Key và cấu hình không ghi ra đĩa, nhập lại mỗi phiên. Đổi URL sẽ xóa key. Chỉ gửi dữ liệu khi được phép. API có thể tính phí. Khi timeout máy chủ vẫn có thể đã nhận yêu cầu.

## Chuẩn bị AI không Internet một lần trên máy tin cậy

1. Tải gói Windows x64 CPU phù hợp CPU máy khách từ [llama.cpp Releases](https://github.com/ggml-org/llama.cpp/releases). Giải nén llama-server.exe cùng toàn bộ DLL vào out/engine hoặc engine cạnh Start.exe. Kiểm tra nguồn gốc, checksum và yêu cầu runtime của gói.
2. Tải một model Instruct GGUF một tệp, ví dụ [Qwen2.5-1.5B-Instruct Q4_K_M](https://huggingface.co/Qwen/Qwen2.5-1.5B-Instruct-GGUF/tree/main). Chép tệp .gguf vào models cạnh Start.exe. Kiểm tra giấy phép trước khi phân phối. Không dùng model chia nhiều phần. Model và runtime không nằm trong bản build.
3. Tạo manifest và nhập SHA-256 theo hướng dẫn đầu trang. Chọn OFFLINE trên máy thử đã ngắt mạng. Agent chọn tệp lớn nhất thỏa RAM trống lớn hơn 2304 MiB + 1,15 lần kích thước tệp. Đây là ước lượng. Nếu máy thiếu RAM, ứng dụng vẫn cho đọc log và xuất báo cáo. Máy yếu nên dùng model nhỏ.
4. llama-server chỉ lắng nghe 127.0.0.1 trên cổng tạm, dùng khóa ngẫu nhiên, CPU tối đa 6 luồng, context 4096. Chờ nạp tối đa 3 phút và trả lời tối đa 5 phút. Sau khi hoàn tất hoặc hủy, ứng dụng dừng tiến trình do nó tạo. Nếu Windows đóng ứng dụng đột ngột, kiểm tra tiến trình còn sót trước khi tháo USB.

## Kiểm tra trước khi triển khai

Chạy trên máy Windows thử nghiệm, so sánh số lượng với Event Viewer trong cùng khoảng thời gian và giới hạn. Thử kênh bị từ chối quyền, rút mạng trước khi mở app, hủy khi nạp model, thử API với dữ liệu được phép, kiểm tra báo cáo HTML và JSON. Bộ kiểm thử trong tests dùng dữ liệu giả và HTTP giả lập. Chưa có ký số, phân tích dump, giải mã toàn bộ thuộc tính SMART thô hoặc tự động sửa lỗi.
