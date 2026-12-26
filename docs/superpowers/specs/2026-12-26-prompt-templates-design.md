# Trang "Mẫu prompt" và nội dung prompt mặc định mới

> Trạng thái: ĐÃ DUYỆT (2026-12-26). Người dùng đã chọn hướng B.

## Mục đích
Người dùng tự sửa được câu chữ và hướng biến thể của prompt viết bài ngay trong app, xem trước bằng bài thật. Đồng thời sửa các chỗ yếu của prompt mặc định để bài viết tốt hơn.

Ngoài phạm vi: phiên bản khối, luật loại trừ, trọng số, chọn trục theo chiến dịch, thêm hoặc xóa khối và trục, prompt của các việc AI khác (lọc từ, gom nhóm, chấm bài).

Không được xảy ra: sửa mẫu làm app không đọc được bài AI trả về; gõ sai tên biến mà không báo; cập nhật app ghi đè bản người dùng đã sửa.

## Hướng đã cân nhắc
- A: chỉ sửa nội dung mặc định. Nhanh, nhưng đổi câu chữ vẫn phải sửa code.
- **B (đã chọn): A + trang sửa khối và giá trị biến thể.**
- C: đủ như bản phân tích 2026-12-19. Nhiều màn hình, khó dùng hơn.

B thay quyết định 2026-12-19 về phiên bản khối: mỗi bài đã viết lưu sẵn prompt đã dùng, nên không cần giữ các bản cũ của khối.

## Màn hình
Mục "Mẫu prompt" ở menu trái, dưới "Hồ sơ thông tin".

```text
Loại bài: [ SEO | Bài dài | Mạng xã hội ]
┌ Các phần ────────────┐┌ Nhiệm vụ · chỉ dùng cho SEO ─────────┐┌ Xem trước ───────────────┐
│ Vai trò              ││ Viết hoàn chỉnh một {{content_type}} ││ Chiến dịch [Đèn ngủ    v]│
│ Bối cảnh             ││ …                                    ││ Bài        [1. Cách… v]  │
│ Văn phong            ││                                      ││ Bạn là cây bút…          │
│ Nhiệm vụ    · đã sửa ││ Chèn: [Từ khóa chính] [Từ phụ] [LSI] ││ …                        │
│ Yêu cầu              ││ ! Không có biến {{main_keywrod}}     ││                          │
│ Định dạng   (khóa)   │└ [Lưu] [Bỏ thay đổi] [Về mặc định] ───┘└──────────────────────────┘
│ ── Hướng biến thể ── │
│ Góc tiếp cận         │
│ Kiểu mở bài          │
│ Cấu trúc             │
└──────────────────────┘
```

- Khối dùng cho nhiều loại bài ghi rõ, ví dụ "Dùng chung cho cả 3 loại bài": sửa một chỗ là đổi cả ba.
- Bấm nút "Chèn" để đưa biến vào chỗ con trỏ. Nút có tên tiếng Việt; biến có thể trống được chèn kèm điều kiện.
- Hướng biến thể: mỗi dòng một giá trị. Ghi rõ "Chỉ dùng khi chiến dịch chọn từ 2 biến thể".
- Xem trước cập nhật theo bản đang gõ, chưa cần lưu. Chưa có chiến dịch nào thì dùng một bài ví dụ có sẵn.
- Rời phần đang sửa dở: hỏi bỏ thay đổi hay ở lại.
- Trang không gọi AI, không tốn tiền.

## Quy tắc khi lưu
| Trường hợp | App làm gì |
|---|---|
| Để trống, dài quá 10.000 ký tự | Không cho lưu |
| Biến không có thật, điều kiện chưa đóng hoặc lồng nhau | Không cho lưu, chỉ rõ chỗ sai |
| Biến "thông tin thật" nằm ngoài Nhiệm vụ và Yêu cầu | Không cho lưu, vì AI chấm bài chỉ nhận phần đó để đối chiếu |
| Bỏ mất biến mà bản mặc định có | Hỏi lại, nêu hậu quả, ví dụ "bài sẽ không có từ khóa chính" |
| Trục biến thể còn dưới 2 giá trị hoặc có giá trị trùng | Không cho lưu |
| Đã có bài viết thuộc loại bài này | Hỏi lại: "Tối đa N bài đã viết sẽ hiện Prompt đã đổi. App không tự viết lại." |

Khối **Định dạng** chỉ xem: app dựa vào nó để tách tiêu đề, meta và nội dung.
Lô đang viết không bị ảnh hưởng, vì prompt đã được chốt lúc bấm viết.

## Nội dung mặc định mới
**Vai trò, Bối cảnh, Văn phong, Định dạng:** giữ nguyên.

**Nhiệm vụ** tách thành ba khối:
- SEO: như hiện nay, thêm mục LSI: "Từ liên quan nên nhắc tới khi hợp ý, không gượng ép".
- Bài dài: đi sâu, giải thích vì sao, có ví dụ và trường hợp ngoại lệ, mỗi mục thêm được ý mới. Từ khóa chỉ cần có trong tiêu đề và mở đầu. Có LSI.
- Mạng xã hội: một ý chính; câu đầu phải khiến người đọc dừng lại; đoạn ngắn; kết bằng một câu hỏi hoặc lời mời. Từ khóa chính nhắc một lần nếu tự nhiên. Không có từ phụ và LSI.

**Yêu cầu** tách thành hai khối: SEO và Bài dài dùng chung bản hiện nay; Mạng xã hội có bản riêng, không đòi tiêu đề phụ. Cả hai giữ quy tắc không bịa, `[CẦN KIỂM TRA: …]` và khối thông tin thật.

**Hướng biến thể** đổi sang các giá trị không chọi với intent và không khiến AI bịa:
- Góc tiếp cận: nhấn vào lỗi thường gặp · nhấn vào tiết kiệm chi phí và công sức · nhấn vào dùng bền lâu · nhấn vào người mới, chưa có kinh nghiệm · nhấn vào các trường hợp khó.
- Kiểu mở bài: đi thẳng vào nhu cầu · dẫn dắt bằng tình huống · đặt câu hỏi ngắn · nêu một hiểu lầm hay gặp.
- Cấu trúc (chỉ SEO và Bài dài): từ tổng quan đến chi tiết · chia theo nhu cầu người đọc · chia theo câu hỏi hay thắc mắc.

**LSI:** lấy LSI đã lưu của từ khóa chính, bỏ từ trùng với từ khóa chính hoặc từ phụ, tối đa 15 từ. Từ khóa chưa có LSI thì prompt không có mục này.

**Độ dài:** bài nhập tay chưa có độ dài thì dùng SEO 1.200, Bài dài 2.000, Mạng xã hội 150 từ. Bài mạng xã hội có kế hoạch nhưng độ dài vẫn là mức mặc định của intent (800–1.500) cũng dùng 150. Phần kiểm tra độ dài sau khi viết dùng đúng con số này.

**Sau khi cập nhật app, các bài đã viết sẽ hiện "Prompt đã đổi" một lần** vì prompt mặc định đổi. Bài cũ vẫn giữ nguyên.

## Biến thể không trùng
Xin K bản thì ra K tổ hợp khác nhau, miễn là số tổ hợp có thể ghép đủ K. Các giá trị vẫn được chia đều, cùng dữ liệu luôn ra cùng kết quả. Không đủ tổ hợp: tab Prompt cảnh báo và nêu số bản khác nhau tối đa.

## Dữ liệu và ranh giới module
- Thêm cột cho bản người dùng sửa cạnh bản mặc định ở `prompt_blocks` và `variation_axes`; trống nghĩa là đang dùng mặc định. Bản cập nhật app chỉ sửa cột mặc định; "Về mặc định" là xóa bản sửa.
- `PromptEngine` thêm dịch vụ đọc, kiểm tra, lưu mẫu và ghép thử với bản chưa lưu. Module này vẫn không tham chiếu Keywords, Campaigns hay ContentGeneration.
- Shell lấy LSI từ Keywords, đếm bài đã viết, và nạp lại tab Prompt cùng Bài đã viết sau khi lưu mẫu.
- Đọc khối và trục theo thứ tự cố định, để prompt không đổi vô cớ.
- Bỏ các phần của `PromptEngine` chưa nơi nào dùng: `ResponseSchema`, `CombinationKey`, `Fingerprint`, `EstimatedTokens`.

## Kiểm thử
Từng quy tắc khi lưu; K bản khác nhau với trục 4-4-4, 2-2, 6-4-3 và bộ mặc định; prompt mặc định của ba loại bài, có và không có LSI; độ dài mặc định; bản sửa còn nguyên sau khi cập nhật mẫu mặc định (MariaDB thật); về mặc định; xem trước không lưu gì; hiển thị trang.

## Em tự quyết, cần xem lại
- Khóa khối Định dạng.
- Các con số: 15 LSI, 10.000 ký tự, độ dài 1.200 / 2.000 / 150 từ.
- Báo "tối đa N bài" theo loại bài, không ghép lại từng bài để đếm chính xác.
