# Battle — bản Unity

Bản C# của BattleGame: thế giới pixel 480×256 rơi, chảy, cháy, sập được; năm võ sĩ có xương, cơ, máu và bốn chi tự lái được, với năm bộ kỹ năng Đất, Nước, Lửa, Gió, Mộc; vũ khí rèn từ chính đất đá của sân; bot, tám con boss (đánh hoặc tự lái), và Sandbox. Viết theo ba lớp: **ECS** (trạng thái và cơ chế), **Model** (dữ liệu JSON), **Module** (các engine ráp vào nhau, mỗi engine một package).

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
| B | mở, đóng lò rèn (xem [Vũ khí](#vũ-khí)) | như bên |
| V | đổi lớp xem: tải trọng, nhiệt, gió… | như bên |
| F5, F9 | lưu, nạp nhanh cả trận | như bên |
| H hoặc F1 | bảng hướng dẫn theo hệ đang chơi, bấm tiếp để xem cách lái thân, rồi cách dùng vũ khí | như bên |

Dải menu dưới màn hình đổi chế độ, nhân vật, đối thủ, sân. Bấm trái là tới, bấm phải là lùi.

### Thân thật

Mỗi võ sĩ là một cơ thể giải phẫu, nên vết thương cũng thật: gãy tay thì tay đó hết đánh, hết niệm; mất chân thì phải bò. Mỗi nút chuột là một bàn tay, và lúc bấm game tự quyết nó là tay thật hay là phép:

- Bấm lên đối thủ trong tầm tay: **đấm**. Kéo chuột ra sau rồi vung tới, càng nhanh càng đau.
- Bấm vào tường hay gờ đá: **bám**. Kéo chuột xuống thì người đu lên, rồi với tay kia lên tiếp.
- Bấm vào vật rời, hoặc giữ G: **nắm**. Vung rồi nhả là ném.
- Bấm chỗ khác: **phép** của hệ, như trước.

Bảng ở góc trái luôn báo lần bấm tới sẽ là gì. Tab đổi sang luôn tay thật hoặc luôn phép. Chạy nhanh, đá và leo tốn hơi; hụt hơi thì yếu và chậm, đi chậm lại là hồi. Bị đất đá vùi thì nhảy vài cái là chui lên.

Nút **Thân thật** trên dải menu tắt hết để về võ sĩ hộp như trước, nhanh và nhảy cao hơn; khi đó Q E lại là cỡ vùng tay.

### Vũ khí

Dao, kiếm, thương, rìu, búa, chùy. Mỗi ô nhỏ trên vũ khí là một chất có thật của thế giới, nên chất quyết định nó nặng bao nhiêu, sắc tới đâu, mau mẻ hay dễ gãy.

**Lấy ở đâu.** Phím B hoặc nút **Lò rèn** mở lò rèn, trận tạm dừng trong lúc đó:

- **Rèn**: chọn bản vẽ, chọn chất cho từng phần, vũ khí rơi ra trước mặt. Chất mờ là không hợp; bấm vào thì lò rèn nói vì sao.
- **Rèn từ đất đá quanh chân**: lấy chính những ô thật trong vòng 14 ô, sân vơi đi đúng chừng ấy. Thiếu chất thì không lấy gì và nói còn thiếu bao nhiêu.
- **Rèn nhanh**: 12 món làm sẵn.
- **Đầu ván**: bật để ván nào cũng có sẵn 2, 4 hoặc 6 vũ khí nằm trên sân.

**Cầm và đánh** (cần bật Thân thật):

- Nhặt: đứng cạnh, chỉ vào bất kỳ chỗ nào trên vũ khí rồi **giữ** chuột trái hoặc phải. Tay tự khép vào chuôi. Bấm giữ thêm nút kia lên vũ khí là cầm hai tay. X khoá tay để khỏi giữ chuột.
- Vung: vũ khí đi theo chuột. Vẩy ngang là chém, đẩy thẳng mũi tới là đâm, búa và chùy thì nện. Quét càng rộng và nhanh càng đau.
- Ném: nhả chuột đúng lúc đang vung.
- Mũi nhọn cắm được vào gỗ và đất. Muốn rút thì nắm lấy nó rồi kéo chuột ngược ra sau.

Chém vào thứ cứng thì lưỡi mòn, cán gỗ có thể gãy đôi. Rìu chặt được gỗ và đất. Ô nào mẻ ra cũng rơi trở lại sân. Bot chưa biết dùng vũ khí.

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
| `Packages/com.battlegame.weapons/Resources/Battle/Weapons` | Vũ khí: bản vẽ từng ô, luật của từng vai (lưỡi, cán…), công thức |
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
dotnet run -c Release --project Battle.Preview -- duel 110 kiem.png --weapon kiem_sat --act swing   nhặt một vũ khí rồi vung: swing thrust hurl
dotnet run -c Release --project Battle.Preview -- boss 600 boss.png --boss lo-co-nham-tuong --move kilnDome
dotnet run -c Release --project Battle.Balance -- 6          bot đấu bot mọi cặp, in tỉ lệ thắng của từng hệ; thêm --body: có thân giải phẫu
```

Các lớp `…GoldenTests` phát lại 181 trận ghi từ bản JavaScript (217.630 khung) và so mã băm của toàn bộ trạng thái sau từng khung.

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

- Đã kiểm: 348 bài kiểm thử đạt trên .NET 8 và trên Mono (loại máy ảo Unity Editor dùng). Lớp Unity (`com.battlegame.client`) đã đối chiếu kiểu với mã tham chiếu chính thức của Unity 6000.3, uGUI, Input System 1.19, và chạy trọn một kịch bản 9.700 khung trên một bản giả lập nhỏ của API Unity: đấu, đổi hệ, lái bốn chi, lò rèn, nhặt và vung vũ khí, bật tắt thân thật, đánh và lái cả tám boss, menu, dừng, lưu nạp, Sandbox.
- Cả dự án, kể cả vũ khí và lò rèn, đã mở, biên dịch sạch và vào Play trong Unity 6000.3.29f1 mà Console không báo lỗi. Thấy dòng đỏ trong Console thì gửi nguyên dòng đó.
- Mọi engine của bản JavaScript đã chuyển xong. Game chưa có âm thanh (bản JS cũng vậy), bot chưa biết dùng vũ khí. Còn lại những gì: [MIGRATION.md](docs/MIGRATION.md).

## Giấy phép phông chữ

Barlow Condensed và Be Vietnam Pro theo giấy phép SIL Open Font License, bản đầy đủ trong `Packages/com.battlegame.client/Third Party Notices.md`.
