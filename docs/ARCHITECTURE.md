# Kiến trúc

## Ba ý chính

**ECS: tách trạng thái khỏi cơ chế.** Thực thể (`Entity`) chỉ là một mã số. Component là `struct` chứa trạng thái đang đổi: `Body`, `Vitals`, `Hand`, `Chunk`… System là cơ chế: đọc và ghi component, không tự giữ trạng thái trận đấu. Lưới pixel và hạt bay có hàng trăm nghìn phần tử nên không làm thành thực thể, mà là mảng phẳng (`CellGrid`, `GrainBuffer`) dùng chung như một tài nguyên của `World`.

**Model: dữ liệu là dữ liệu.** Mọi con số của game nằm trong JSON, nạp một lần thành các đối tượng chỉ đọc (`MaterialTable`, `CharacterDef`, `KitDef`, `ArenaDef`…). Component chỉ trỏ tới chúng. Gõ sai tên, sai kiểu, thiếu số hay thừa số đều báo lỗi ngay lúc khởi động, kèm tên file và đúng chỗ sai.

**Module: mỗi engine là một mảnh ráp vào.** Một module khai nó cần module nào, rồi cài tài nguyên, system và phần lưu trạng thái của mình. `EngineBuilder` kiểm phụ thuộc và sắp thứ tự cài. Module dưới không biết module trên có tồn tại.

## Các module

Mỗi module là một package và một assembly riêng, chỉ được tham chiếu xuống dưới. Trừ `client`, không module nào thấy được `UnityEngine` (`noEngineReferences`), nên trình biên dịch tự giữ ranh giới giùm.

```
 client            Unity: thiết bị vào, hình ra
   ▼
 game              ráp đủ bộ, nạp mọi nội dung
   ▼
 bossview   bodyview   weaponview        hình của từng engine, vẽ qua view
   ▼            ▼          ▼
 boss        embody ◄── wield            ba engine ghép vào trận
   │          │   ▼       ▼
   │          │ anatomy  weapons         hai engine chạy một mình được,
   ▼          │   │        │             chỉ cần model và core
 modes ◄ view │   │        │             luật và hình nền
   ▼          ▼   │        │
 elements ─► actors ─► matter ─► model ─► core
```

| Module | Lo việc gì | Cửa vào |
|---|---|---|
| core | Thực thể, component, system, sự kiện, ráp module, toán tất định, lưu và nạp | `World`, `EngineBuilder`, `DMath`, `StateWriter` |
| model | Đọc và kiểm JSON | `GameModel.Load(nguồn)` |
| matter | Ô lưới, khối rơi, hạt bay, gió, nhiệt, phản ứng, kết cấu chịu lực | `MatterWorld` |
| actors | Máu, mana, trạng thái, sát thương, di chuyển, giáp đá, phe, túi hiệu ứng | `ActorWorld`, `Effects` |
| elements | Bàn tay, năm bộ kỹ năng, đạn, giằng co khối, dây leo, bot | `ElementsWorld`, `ElementKit` |
| modes | Đấu tay đôi, bốn bot, Sandbox | `Match`, `Sandbox`, `BattleEngine.Create` |
| view | Vẽ trận đấu ra ảnh 960×512 và một danh sách hộp, chữ cho HUD | `BattleView`, `GameLoop` |
| boss | Boss nhiều chi bằng pixel thật: chân bám, treo, rơi, pha máu, đòn theo bước, người lái, chế độ Đánh boss; tám con boss | `BossWorld`, `BossScript` |
| anatomy | Cơ thể giải phẫu: xương, cơ, da, máu, dáng đi, thăng bằng, leo trèo, cầm nắm, chi đứt. Không biết gì về võ sĩ hay lưới pixel | `BodyWorld`, `IBodyHost` |
| embody | Gắn cơ thể vào võ sĩ: hộp thân bám theo cơ thể, đòn của game thành vết thương, cú đấm của cơ thể thành đòn của game, hai nút chuột chia cho tay thật và phép | `EmbodyWorld`, `ControlLatch` |
| weapons | Vũ khí vi điểm ảnh: rèn, bay, cắm, vung, mòn, gãy. Không biết gì về võ sĩ, bàn tay hay lưới pixel | `WeaponWorld`, `IWeaponHost` |
| wield | Đặt vũ khí vào trận: nằm trên sân pixel, trong tay cơ thể, trúng người, boss và địa hình; bàn rèn | `WieldWorld`, `ForgeBench` |
| bossview, bodyview, weaponview | Hình và thẻ của boss; hình cơ thể, vết thương, bảng hai bàn tay; hình vũ khí và tên món đang chỉ vào | `BossOverlay`, `BodyOverlay`, `WeaponOverlay` |
| game | Ráp mọi module và mọi phần hình thành game đầy đủ | `GameContent.Load`, `FullGame.Create`, `FullGame.CreateView` |
| client | Chuột, phím, đưa ảnh và HUD lên màn hình Unity | `BattleGame` |

## Một khung chạy thế nào

Nhịp cố định 60 khung mỗi giây. Mỗi system đăng ký vào một pha; thứ tự các pha không đổi. In thứ tự thật bằng `dotnet run --project Battle.Tests -- systems`:

| Pha | Chạy gì |
|---|---|
| Command | vào ván mới nếu có yêu cầu, gắn hay tháo thân giải phẫu, rải vũ khí đầu ván, nét cọ Sandbox, lệnh bấm nút, rồi đồng hồ sang khung mới |
| Actor | từng võ sĩ đi hết dây chuyền: còn sống → engine lái → mục tiêu → hồi mana → trạng thái → ý định của bot → chia hai bàn tay → bước đi → va chạm → mặt đất. Có thân giải phẫu thì ba công đoạn cuối nhường cho cơ thể tự bước. Sau cùng chi đứt và xác rơi xuống |
| Ability | từng bàn tay đi hết dây chuyền: người hoặc bot → ngắm → phím → hồi chiêu → bộ kỹ năng; rồi giằng co khối |
| Projectile | Hỏa Cầu, Phong Nhận, Hạt Mầm |
| Field | gió thổi lên ô, hạt, thân, đạn, khối |
| Rigid | khối rơi, va, đè, vỡ, nhập lại địa hình |
| Grain | hạt bay |
| Cell | rơi, chảy, cháy, truyền nhiệt, phản ứng, chuyển thể |
| Structure | neo, tải trọng, mỏi, sập |
| Rules | thắng thua |
| Commit | chốt khung, cho mảng yên tĩnh ngủ; rồi mọi vũ khí rời tay bay, rơi, cắm, trúng người |

Võ sĩ và bàn tay chạy theo `EntityPipeline`: xong trọn vẹn người 1 rồi mới tới người 2. Mỗi công đoạn vẫn là một lớp nhỏ, và module khác chen công đoạn của mình vào giữa được (ví dụ `BotWalkStage` của elements nằm trong dây chuyền của actors).

## Module nói chuyện với nhau bằng gì

- **Gọi xuống**: gọi thẳng cửa vào của module dưới.
- **Hỏi ngược lên**: module dưới đặt ra một cổng (interface) có sẵn bản mặc định, module trên cài bản thật. Cổng hiện có: `IBodyPort`, `IChunkPort`, `IGrainPort`, `IHeldCells` (matter), `IHandPort`, `IActorDriver`, `IStatusTick` (actors), `IMatchMode` (modes), `IBodyHost`, `IBodyExtension`, `HoldKind` (anatomy), `IWeaponHost` (weapons). Phần hình thì kế thừa lớp `ViewExtension` (view).
- **Báo ra ngoài để hiển thị**: ghi vào hàng đợi sự kiện (`SparkFx`, `DamageFx`, `RingFx`…). Mô phỏng không bao giờ đọc lại các sự kiện này, nên vẽ nhiều hay ít không đổi kết quả trận đấu. `ViewTests.Drawing_NeverChangesTheFight` canh điều đó.

## Boss được ráp thế nào

Module `boss` cắm vào các cổng có sẵn: `IActorDriver` để lái trọn thân một nhân vật, `IHeldCells` để chân bám trần không bị tính là sập, `IMatchMode` để thành chế độ Đánh boss. Các module bên dưới không biết boss là gì.

Phần chung nằm trong `Engine/`. Mỗi khung, `BossDriver` đưa một boss đi qua đúng một trình tự: chân còn nối liền không → mọc và bước chân → treo hay rơi → pha máu và nhịp → nội tại → đòn → chuyển động → chạm đất → vẽ lại chi lên lưới pixel. Chi là ô vật chất thật, nên chặt, đốt, đục đều làm đứt được.

Phần riêng của mỗi con:

| Mảnh | File | Có gì |
|---|---|---|
| Dữ liệu | `Resources/Battle/Bosses/<id>.json` | máu, giáp, chi, pha, đòn, luật chọn đòn của AI, nút của người lái, chữ, màu |
| Số | `<Tên>Numbers.cs` | mục `numbers` của JSON thành các trường có tên; thiếu hay thừa một số là báo lỗi lúc khởi động |
| Trí nhớ | `<Tên>State.cs` | trạng thái riêng của boss và của đòn đang ra; một hàm `Sync` lo cả lưu, nạp và băm |
| Cơ chế | `<Tên>Script.cs`, `<Tên>Moves.cs` | lớp con của `BossScript`: rình ở đâu, nội tại, khi nào hở Lõi, từng đòn |
| Hình | `bossview/Painters/<Tên>Painter.cs` | lớp con của `BossPainter`, chỉ đọc trạng thái |

Một đòn là một hàm được gọi mỗi khung. Nó đi theo bước `Sub` và đồng hồ `T` của bước đó:

```csharp
void AnvilSlam()                                  // rút gọn từ FurnaceMoves.cs
{
    BossMove m = Now;
    if (m.Sub == 0)                               // lấy đà: người chơi có 0,38 giây để né
    {
        m.Drive = 0;
        if (m.T < .38) return;
        Body.Vy = -195;
        Next("GIÁNG BÚA ĐE!");                    // sang bước 1, đồng hồ về 0
        return;
    }
    if (!Body.Ground || m.T < .16) return;
    Do.Hit(Cx, Body.Y + Body.H, N.SlamR, N.SlamDmg, 165, 225, new Cause(Me, Element.Fire, M.Dir), .4);
    End(1.3);                                     // hết đòn, nghỉ 1,3 giây
}
```

Trong lớp của boss, `N` là bảng số, `S` là trí nhớ của nó, `M` là trí nhớ của đòn đang ra. AI và người lái dùng chung mọi đòn, chỉ khác cách nhắm. Người lái là component `BossPilot` với vài con số mỗi khung, nên tay cầm hay gói tin mạng chỉ cần ghi vào đó.

## Thân giải phẫu được ráp thế nào

Hai module, vì có hai việc khác hẳn nhau. `anatomy` mô phỏng một cơ thể và chỉ nhìn ra ngoài qua `IBodyHost` (chỗ này rắn không, mặt đất ở đâu, cho xin một nắm sỏi), nên chạy một mình trên một thế giới mẫu cũng được: `AnatomyTests` làm vậy. `embody` là cầu nối: cài `IBodyHost` trên lưới pixel và lái võ sĩ qua `IActorDriver`.

Mỗi khung, một võ sĩ có thân đi qua `BodyDriver`:

1. **Cảm thấy thế giới.** Hộp thân bị ai dời hay đẩy từ khung trước (khối chở, gió, đòn hất) thì cơ thể chịu đúng ngần ấy. Phần vận tốc do chính kit của mình sinh ra (lướt, húc) là *tự lao đi*: chân chạy theo chứ không bị coi là bị xô.
2. **Ý định thành điều khiển.** `ControlOps` đổi phím chuột thành bốn chi cho người chơi; bot chỉ cần hướng đi.
3. **Cơ thể bước** (`LocomotionOps`): trọng tâm → dáng đi → điểm phải bước tới để khỏi ngã → phản xạ → đặt bàn chân → lực đất đẩy lên → nhảy, nổi, leo → dời cả người theo F = ma → va chạm → tư thế từng khớp.
4. **Hộp thân ôm theo cơ thể**, để mọi luật cũ (đạn, kết cấu, AI) vẫn thấy một võ sĩ như thường.

Chiều ngược lại: đòn của game thành vết thương theo phần sát thương lọt qua được (`BodyDriver.AfterHit`), cú đấm và vật ném của cơ thể thành `Blow` của game (`StrikeOps`). Hết máu thì người gục thành xác; chi nào đứt thì rơi ra và nằm lại.

| Muốn đổi | Sửa ở |
|---|---|
| Thể hình: cơ, mỡ, xương, phổi, màu da, tóc, áo | `anatomy/Resources/Battle/Body/builds.json` |
| Xương, khớp, giới hạn góc, hụt hơi thì yếu đi bao nhiêu · độ bền từng loại mô · sức cầm | `skeleton.json` · `tissues.json` · `grasp.json` cùng thư mục |
| Nhân vật nào mang thể hình nào, đấm đau cỡ nào, lướt xa cỡ nào, bỏng nặng cỡ nào, luật chia hai nút chuột | `embody/Resources/Battle/Body/embody.json` |

**Bàn tay nào làm gì.** `HandArbiter` quyết một lần lúc bấm và giữ tới khi nhả: đang cầm vật → vung, ném; trỏ trúng vật rời, đối thủ hay chỗ bám trong tầm tay → tay thật; còn lại → phép của kit. Tab đổi sang luôn tay thật hoặc luôn phép.

**Bật tắt.** `EmbodyWorld.Mode`: `Everyone` (mặc định), `Nobody` (mọi người là hộp thân 9 × 18 như trước), `Manual` (tự gọi `Attach`, `Detach`). Nhân vật nào có component `BodyControls` thì người chơi lái từng chi; client chỉ gom phím qua `ControlLatch`.

**Thêm một loại vật cầm được** (như module `wield` làm với vũ khí): viết một lớp con của `HoldKind` rồi đưa vào `BodyWorld.Holdables`. Bắt buộc thì chỉ có: có những vật nào, ở đâu, nặng bao nhiêu, nắm vào đâu. Những hàm còn lại có sẵn cách làm chung: vung thì đánh thế nào, kẹt thì rút ra sao, buông thì bay kiểu gì.

## Vũ khí được ráp thế nào

Cũng hai module như cơ thể. `weapons` chỉ biết ô vi, chất và chuyển động; nó hỏi thế giới qua `IWeaponHost` (chỗ này rắn không, lấy một ô, trả một ô, ai đứng đâu, giáng đòn này) nên chạy một mình trên một thế giới mẫu được: `WeaponTests` làm vậy. `wield` cài cổng đó trên lưới pixel và đưa vũ khí vào tay cơ thể qua `WeaponKind : HoldKind`. Hai engine `weapons` và `anatomy` không biết nhau.

Một vũ khí là một lưới ô vi, mỗi cạnh bằng nửa ô sân (bốn ô vi là một ô sân). Mỗi ô có chất, vai (lưỡi, mũi, cán…) và độ lành. Khối lượng, trọng tâm, độ sắc đều **tính từ những ô còn lại** (`ShapeOps.Derive`), không ghi ở đâu cả: mẻ lưỡi thì cùn đi, gãy đầu thì nhẹ đi.

| Việc | Lớp | Luật chính |
|---|---|---|
| Rèn | `ForgeOps` | từ không khí, hay lấy ô thật quanh một chỗ; thiếu thì không lấy gì |
| Cầm, chạm tường | `HoldOps` | mũi cắm vào chất mềm hơn; vung đủ mạnh thì chặt ra ô; còn lại bị chặn, không xuyên tường |
| Trúng người, đỡ nhau | `StrikeOps` | đâm, chém hay nện tuỳ điểm chạm và hướng đi; lực = khối lượng × tốc độ × sắc × cú vung có ra dáng không |
| Mòn, mẻ, gãy | `WearOps` | so độ cứng hai bên; mô-men uốn quá sức kéo của mặt cắt thì gãy ở đó |
| Rời tay | `FlightOps` | thương tự xoay mũi theo hướng bay, rìu và búa quay tròn; nằm yên thì ngủ |

**Vật chất không mất đi đâu.** Ô mẻ ra gom thành vụn trên vũ khí, đủ một ô sân thì bay ra thành hạt thật; phần lẻ của món đã vỡ hết nằm trong `WeaponWorld.Dust`. `WieldTests` đếm lại từng khung.

`ForgeBench` giữ lựa chọn của lò rèn và nói vì sao một chất không hợp. Nó không dính giao diện: `ForgePanel` của client chỉ bày nó ra thành nút và chữ.

## Luật phải giữ để trận đấu tất định

Cùng hạt giống và cùng thao tác thì phải ra cùng một trận, trên mọi máy. Nhờ vậy mới so được với bản JS, lưu và phát lại được, và sau này chơi mạng được.

1. Ngẫu nhiên chỉ lấy từ `MatterWorld.Random`. Phần vẽ có nguồn ngẫu nhiên riêng.
2. `sin`, `cos`, `pow`, `atan2`, `hypot`, làm tròn: dùng `DMath`, không dùng `Math` hay `Mathf`.
3. Duyệt thực thể theo `ComponentPool` (giữ đúng thứ tự thêm vào). Không duyệt `Dictionary` hay `HashSet` trong mô phỏng.
4. Không đọc giờ máy, `Time.deltaTime` hay bàn phím trong system. Đầu vào đi qua `PlayerInput` và `HandCommands`.
5. Trạng thái nào ảnh hưởng tới khung sau thì phải có mặt trong một `IStateSection`. Các bài `SaveThenLoad…` và `SaveAndLoad…` (trong `MatchTests`, `BossTests`, `AnatomyTests`, `EmbodyTests`, `WeaponTests`, `WieldTests`) bắt được phần bị quên.

## Mở rộng

Bốn mục đầu chỉ sửa JSON trong `Packages/com.battlegame.model/Resources/Battle`.

**Thêm một chất.** Thêm một mục ở *cuối* danh sách `materials` của `materials.json`; muốn nó cháy hay phản ứng thì thêm vào `transitions` hoặc `reactions`:

```json
{ "key": "OIL", "name": "Dầu", "kind": "liquid", "color": "#3a2f1c", "weight": 0.3, "cond": 0.2, "cool": 0.4, "dens": 8, "disp": 3, "movep": 1 }
```
```json
{ "id": "oil-ignite", "material": "OIL", "above": 90, "chance": 0.1, "to": "FIRE", "life": [40, 80], "text": "Dầu > 90° → Lửa" }
```

Thêm một dòng vào `tools` của `modes.json` là có cọ dầu trong Sandbox.

**Thêm nhân vật.** Thêm một mục vào `characters.json` với hệ có sẵn. Menu tự hiện. Muốn thể hình riêng thì thêm vào `builds.json` và `fighters` của `embody.json`; không thêm thì dùng thể hình chung.

**Thêm sân.** Thêm một mục vào `arenas.json`: danh sách nét dựng, có thể dựng tiếp lên sân khác bằng `from`.

**Cân bằng.** Mọi con số của bộ kỹ năng nằm trong `kits.json`, vật lý trong `rules.json`, vũ khí trong `weapons.json`.

**Thêm một hệ** (ví dụ Sét): viết lớp `LightningKit : ElementKit` trong module elements, thêm mục vào `kits.json`, đăng ký một dòng trong `ElementsModule`. Lớp cha liệt kê đủ: bốn nút, vật đang cầm, và cách bot dùng.

**Thêm một vũ khí.** Thêm một mục vào `blueprints` của `weapons/Resources/Battle/Weapons/weapons.json`. Bản vẽ là chữ, mỗi ký tự một ô vi, mũi quay sang phải:

```json
{
  "key": "gay", "name": "Gậy", "flight": "spin", "sharp": 0.2, "mass": 1.1,
  "art": ["FFHHHHHHHHHHHHHHHHFF"],
  "legend": { "F": "FACE:staff", "H": "HANDLE:staff" },
  "slots": { "staff": ["Thân gậy", "WOOD"] }, "main": "staff",
  "grip": { "front": [12, 0], "back": [6, 0] }, "twoHands": true, "gripAnywhere": true
}
```

`mass` là cân nặng của món đồ khi làm bằng chất gốc; đổi chất thì nặng nhẹ tự đổi theo. Lò rèn tự hiện bản vẽ mới. Thêm một dòng vào `recipes` thì có luôn nút rèn nhanh, và nó được rải ra sân đầu ván. Một chất mới của `materials.json` muốn rèn được thì khai khối lượng riêng và độ bám tay ở mục `materials` của cùng file.

**Thêm một boss.**

1. Thêm `Bosses/<id>.json` và ghi id vào `Bosses/index.json`.
2. Viết ba lớp Numbers, State, Script (chép từ con gần giống nhất), rồi thêm script vào `BossCatalog.StandardScripts`. Tên đòn và tên điều kiện trong JSON phải khớp với `Move("…")` và `When("…")` trong `Define()`; sai thì báo lỗi kèm danh sách tên đang có.
3. Viết lớp hình và thêm vào `BossOverlay`. Chưa có hình thì boss hiện ra là một khối bầu dục cùng các chi của nó, vẫn chơi được.

Menu, bảng mẹo, nút lái tự hiện. `BossTests` tự chạy trên mọi boss trong danh sách: lưu và nạp giữa trận, đòn nào cũng ra và dứt được, chết thì buông hết, vẽ không làm đổi trận.

**Cân bằng boss.** Số nằm ở mục `numbers` và `difficulties` trong file JSON của từng con.

**Thêm một engine.** Viết module mới trong package riêng rồi đưa vào lúc ráp, không sửa module nào có sẵn:

```csharp
sealed class HailModule : IEngineModule               // mưa đá: nửa giây rơi một viên sỏi
{
    public string Name => "hail";
    public IReadOnlyList<string> Requires { get; } = new[] { "matter" };

    public void Install(ModuleContext ctx)
    {
        Hail hail = ctx.Provide(new Hail());
        ctx.AddSystem(Phase.Projectile, new HailSystem(hail, ctx.Resource<MatterWorld>()));
        ctx.AddState(StateOrder.Rules + 10, new HailSection(hail));    // để lưu, nạp, băm gồm cả phần này
    }
}

Engine = FullGame.Create(Content, new HailModule());                // trong BattleGame.cs
```

Ví dụ đầy đủ, cùng với dầu và nhân vật mới ở trên, nằm trong `Packages/com.battlegame.tests/Tests/ExtensionTests.cs` và được kiểm mỗi lần chạy test.

**Thân do engine khác lái** (boss và thân giải phẫu đều làm vậy): gắn component `Driver` trỏ tới một `IActorDriver`. Bên lái nhận phần nào thì module actors nhường đúng phần đó: trọn khung, chỉ chuyển động, hay chỉ cách nhận đòn. Mana, trạng thái, phe, mục tiêu vẫn dùng chung.

## Lớp Unity

`BattleGame` là điểm nối duy nhất. Mỗi khung hình: đọc thiết bị → `GameLoop.Advance` chạy đủ số khung 60 Hz → chép ảnh 960×512 vào một `Texture2D` → ghi HUD ra uGUI. Không có luật chơi nào trong package này.

- Bấm Play ở scene nào cũng vào game (`BattleBootstrap`). Muốn tự xếp scene thì đặt sẵn component **Battle Game** lên một GameObject. Muốn tắt hẳn thì thêm `BATTLE_NO_BOOTSTRAP` vào Scripting Define Symbols.
- Thêm tay cầm hay cảm ứng: viết một lớp `IDevices` trong `Devices.cs`.
- Muốn thay phần vẽ bằng sprite, tilemap hay shader của Unity: đọc thẳng `MatterWorld.Cells`, `ActorWorld` và hàng đợi sự kiện ở client, bỏ `BattleView`. Mô phỏng không đổi.
- Ý định của người chơi được ghi ngay trước mỗi khung mô phỏng, nên cú bấm rơi vào lúc khựng hình vẫn không mất.

## Lưu, phát lại, chơi mạng

`Engine.Save()` chụp trọn trận đấu thành một mảng byte, `Load()` dựng lại và chạy tiếp y hệt. `Engine.Hash()` cho một số 32 bit để so hai máy. `World` không có biến toàn cục, nên một tiến trình chạy được nhiều trận cạnh nhau. Đủ nền cho phát lại, hoàn tác và mạng kiểu lockstep hoặc rollback; phần truyền mạng chưa làm.
