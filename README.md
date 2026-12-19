# Battle — bản Unity

Bản C# của BattleGame: thế giới pixel 480×256 rơi, chảy, cháy, sập được; năm võ sĩ có xương, cơ, máu và bốn chi tự lái được, với năm bộ kỹ năng Đất, Nước, Lửa, Gió, Mộc; bot, tám con boss (đánh hoặc tự lái), và Sandbox. Viết theo ba lớp: **ECS** (trạng thái và cơ chế), **Model** (dữ liệu JSON), **Module** (các engine ráp vào nhau, mỗi engine một package).

Bản JavaScript trong thư mục `BattleGame` bên cạnh vẫn giữ nguyên, dùng làm chuẩn để so kết quả từng khung.

## Mở và chơi

1. Cài [Unity Hub](https://unity.com/download). Trong Hub: **Installs ▸ Install Editor ▸ Unity 6.3 LTS**.
2. **Projects ▸ Add ▸ Add project from disk**, chọn thư mục `BattleGameUnity` này. Hub hỏi phiên bản thì chọn bản 6000.3 vừa cài.
3. Mở dự án. Lần đầu cần mạng và lâu hơn bình thường, vì Unity tải Input System, Test Framework rồi nhập toàn bộ file.
4. Dự án tự tạo scene `Assets/Scenes/Battle.unity`. Bấm **Play**.

Khung Game để 1920×1080 thì hình phóng đúng hai lần, nét nhất.

### Phím

| Phím | Đấu tay đôi, đánh boss | Sandbox |
|---|---|---|
| A D hoặc ← → | đi; nhấn đúp: chạy nhanh | |
| W, Space, ↑ | nhảy; đang ngã thì giữ để đứng dậy | Space: dừng / chạy |
| S | thụp xuống, gồng người | |
| Chuột trái, chuột phải | tay trước, tay sau (xem [Thân thật](#thân-thật)) | trái: tô · phải: xoá |
| F, Shift | cận chiến, di chuyển nhanh của hệ | |
| Q, E | đá chân sau, đá chân trước | |
| Z, C | đưa bàn chân sau, chân trước theo con trỏ | |
| G hoặc chuột giữa | nắm, bốc, túm; nhả ra là ném | |
| X, Tab | khoá tay đang cầm; đổi thế hai tay | |
| Lăn chuột | cỡ vùng phép; đang cầm vật thì xoay cổ tay | lăn chuột hoặc [ ]: cỡ cọ |
| 1–5 | đổi hệ ngay trong trận | 1–0: chọn công cụ |
| R hoặc Enter | ván mới | dựng lại cảnh |
| P | dừng / chạy | dừng / chạy · N: chạy từng khung |
| V | đổi lớp xem: tải trọng, nhiệt, gió… | như bên |
| F5, F9 | lưu, nạp nhanh cả trận | như bên |
| H hoặc F1 | bảng hướng dẫn theo hệ đang chơi, bấm lần nữa để xem cách lái thân | như bên |

Dải menu dưới màn hình đổi chế độ, nhân vật, đối thủ, sân. Bấm trái là tới, bấm phải là lùi.

### Thân thật

Mỗi võ sĩ là một cơ thể giải phẫu, nên vết thương cũng thật: gãy tay thì tay đó hết đánh, hết niệm; mất chân thì phải bò. Mỗi nút chuột là một bàn tay, và lúc bấm game tự quyết nó là tay thật hay là phép:

- Bấm lên đối thủ trong tầm tay: **đấm**. Kéo chuột ra sau rồi vung tới, càng nhanh càng đau.
- Bấm vào tường hay gờ đá: **bám**. Kéo chuột xuống thì người đu lên, rồi với tay kia lên tiếp.
- Bấm vào vật rời, hoặc giữ G: **nắm**. Vung rồi nhả là ném.
- Bấm chỗ khác: **phép** của hệ, như trước.

Bảng ở góc trái luôn báo lần bấm tới sẽ là gì. Tab đổi sang luôn tay thật hoặc luôn phép. Chạy nhanh, đá và leo tốn hơi; hụt hơi thì yếu và chậm, đi chậm lại là hồi.

Nút **Thân thật** trên dải menu tắt hết để về võ sĩ hộp như trước, nhanh và nhảy cao hơn; khi đó Q E lại là cỡ vùng tay.

### Đánh boss và lái boss

Bấm **Đánh boss** trên dải menu, rồi chọn boss, độ khó và nhân vật của bạn. Đang đánh thì bấm H để xem mẹo của đúng con boss đó cho hệ bạn đang cầm.

Bấm **Lái boss** để đổi vai: bạn cầm boss, nhân vật kia do bot cầm.

| Phím | Lái boss |
|---|---|
| A D (và W S với boss bay hoặc treo trần; W là nhảy với Cóc và Lò Cổ) | di chuyển |
| Chuột | tay của boss, chạm vào người thì khoá mục tiêu đó |
| Chuột trái, chuột phải, F, Shift | bốn đòn; giữ để cầm khối, vẩy rồi thả để ném |
| Q E hoặc lăn chuột | cỡ tay |

## Thư mục

| Thư mục | Có gì |
|---|---|
| `Packages/com.battlegame.*` | Toàn bộ mã nguồn, mỗi module một package |
| `Packages/com.battlegame.model/Resources/Battle` | Nội dung game dạng JSON: chất, nhân vật, bộ kỹ năng, sân, luật |
| `Packages/com.battlegame.boss/Resources/Battle/Bosses` | Mỗi boss một file JSON: máu, đòn, luật AI, số cân bằng, chữ |
| `Packages/com.battlegame.anatomy/Resources/Battle/Body` | Cơ thể: thể hình từng người, xương, khớp, mô, sức cầm |
| `Packages/com.battlegame.embody/Resources/Battle/Body` | Ai mang thể hình nào, đấm đau cỡ nào, luật chia hai nút chuột |
| `Assets` | Để dành cho scene, prefab, hình, âm thanh |
| `dotnet` | Chạy cùng mã đó bằng .NET, không cần Unity: kiểm thử, đo tốc độ, xuất ảnh, đo cân bằng |
| `tools/golden-recorder` | Ghi vết mẫu từ bản JavaScript |
| `docs` | [ARCHITECTURE.md](docs/ARCHITECTURE.md): kiến trúc và cách mở rộng · [MIGRATION.md](docs/MIGRATION.md): file JS nào thành file C# nào, khác chỗ nào, còn thiếu gì |

## Kiểm thử

**Trong Unity:** Window ▸ General ▸ Test Runner ▸ EditMode ▸ Run All. Ước chừng 10 đến 20 phút, phần lớn là các lớp `…GoldenTests`; muốn nhanh thì chỉ chạy các lớp còn lại.

**Không cần Unity** (cần .NET SDK 8 trở lên):

```
cd dotnet
dotnet run -c Release --project Battle.Tests                 tất cả: khoảng 7 phút
dotnet run -c Release --project Battle.Tests -- MatchTests   chỉ một nhóm
dotnet run -c Release --project Battle.Tests -- bench        đo tốc độ từng phần
dotnet run -c Release --project Battle.Preview -- duel 600 tran.png   chạy 600 khung rồi xuất ảnh
dotnet run -c Release --project Battle.Preview -- duel 300 dam.png --act punch   một động tác của thân: walk run kick climb grab cast crouch lie
dotnet run -c Release --project Battle.Preview -- boss 600 boss.png --boss lo-co-nham-tuong --move kilnDome
dotnet run -c Release --project Battle.Balance -- 6          bot đấu bot mọi cặp, in tỉ lệ thắng của từng hệ; thêm --body: có thân giải phẫu
```

Các lớp `…GoldenTests` phát lại 171 trận ghi từ bản JavaScript (208.530 khung) và so mã băm của toàn bộ trạng thái sau từng khung.

## Nếu gặp trục trặc

- **Package Manager báo không tải được gói:** kiểm tra mạng rồi mở lại dự án. Chỉ lần đầu mới cần mạng.
- **Unity hỏi bật Input System mới:** chọn Yes, Unity tự khởi động lại.
- **Hình nhoè:** trong khung Game chọn độ phân giải 1920×1080 thay cho Free Aspect.
- **Bấm phím không ăn:** bấm chuột vào khung Game một lần để nó nhận phím.
- **Console báo "Nội dung game có lỗi":** một file JSON bị gõ sai; dòng lỗi ghi rõ file và chỗ sai.
- **Cài đặt Player lạ hoặc báo lỗi:** đóng Unity, xoá `ProjectSettings/ProjectSettings.asset`, mở lại, rồi vào menu **Battle ▸ Đặt lại cài đặt Player**.

## Xuất ra file chạy

File ▸ Build Profiles ▸ Windows ▸ Build. Scene Battle đã nằm sẵn trong danh sách.

## Tình trạng

- Đã kiểm: 294 bài kiểm thử đạt trên .NET 8 và trên Mono (loại máy ảo Unity Editor dùng). Lớp Unity (`com.battlegame.client`) đã đối chiếu kiểu với mã tham chiếu chính thức của Unity 6000.3, uGUI, Input System 1.19, và chạy trọn một kịch bản 9.100 khung trên một bản giả lập nhỏ của API Unity: đấu, đổi hệ, lái bốn chi, bật tắt thân thật, đánh và lái cả tám boss, menu, dừng, lưu nạp, Sandbox.
- Dự án đã mở và biên dịch sạch trong Unity 6000.3.29f1. **Bốn package mới của thân giải phẫu (`anatomy`, `embody`, `bodyview`, `game`) thì chưa được mở trong Unity thật.** Có lỗi đỏ trong Console thì gửi nguyên dòng lỗi.
- Chưa chuyển: vũ khí. Game chưa có âm thanh (bản JS cũng vậy). Kế hoạch ở [MIGRATION.md](docs/MIGRATION.md).

## Giấy phép phông chữ

Barlow Condensed và Be Vietnam Pro theo giấy phép SIL Open Font License, bản đầy đủ trong `Packages/com.battlegame.client/Third Party Notices.md`.
