# Từ bản JavaScript sang bản Unity

Nguồn: `BattleGame/engines/pixel` v12.1, `engines/boss`, `engines/body`, `engines/weapons`, và các cầu nối trong `bridges`. Đích: các package `com.battlegame.*`. Bản JS không bị sửa file nào.

## File nào thành file nào

| JavaScript | C# |
|---|---|
| `kernel/kernel.js`, `kernel/contracts.js`, `engine.json` | `core`: `EngineBuilder`, `IEngineModule`; cổng trong `Ports.cs` của từng module |
| `physics/px.core.js` | `core`: `SimRandom`, `DMath` · `model`: `rules.json` |
| `physics/px.materials.js` | `model`: `materials.json`, `MaterialTable` |
| `physics/px.world.js` | `matter`: `CellGrid`, `MatterWorld.Carve`, `ArenaBuilder` |
| `physics/px.bodies.js` | `matter`: `OccupancySystem`, component `Body` |
| `physics/px.particles.js` | `matter`: `GrainBuffer`, `GrainSystem`; tia lửa thành sự kiện `SparkFx` |
| `physics/px.automaton.js` | `matter`: `CellSystem` |
| `physics/px.structure.js` | `matter`: `StructureSystem` |
| `physics/px.chunks.js` | `matter`: `ChunkOps`, `ChunkSystem`, component `Chunk` |
| `physics/px.fields.js` | `matter`: `ForceField`, các `Wind…System` |
| `physics/px.query.js` | `matter`: `Disc` |
| `physics/px.step.js` | `core`: `Phase`, `Schedule` |
| `fighters/fighters.js` | `model`: `characters.json`, `statuses.json` · `actors`: các component, `MoveStages`, `VitalStages`, `ActorWorld` |
| `skills/sk.data.js` | `model`: `elements.json`, `statuses.json` |
| `skills/sk.verbs.js` | `model`: `EffectBag` · `actors`: `Effects` |
| `skills/sk.hand.js` | `elements`: `HandOps`, `HandSystems`, component `Hand` |
| `skills/sk.grip.js` | `elements`: `GripOps`, component `ChunkGrip` |
| `skills/sk.shots.js` | `elements`: `ShotOps`, component `Shot` |
| `skills/sk.bot.js` | `elements`: `BotOps`, component `BotMind` |
| `skills/kits/kit.dat.js`, `kit.nuoc.js`, `kit.lua.js`, `kit.gio.js` | `model`: `kits.json` · `elements`: `EarthKit`, `WaterKit`, `FireKit`, `WindKit` |
| `skills/kits/moc/*.js` | `elements/Kits/Wood`: `WoodKit` và `VineOps` (Body: mọc, uốn · Sense: cân, chạm · Bond: trói, thả · Strain: bẻ gãy · Step: mỗi khung) |
| `game/modes.js` | `model`: `arenas.json`, `modes.json` · `modes`: `Match` |
| `game/sandbox.js` | `modes`: `Sandbox` |
| `game/render.js` | `view`: `TerrainPainter`, `ActorPainter`, `KitOverlay`, `OverlayPainter`, `HudPainter` |
| `game/ui.js`, `game/boot.js`, `index.html` | `client`: `MenuBar`, `PlayerController`, `Devices`, `BattleGame` |
| `game/tests/*` | các vết mẫu trong `dotnet/golden` và package `tests` |
| `boss/boss_engine.js` | `boss/Engine`: `BossDriver` (một khung), `LimbOps` (chi), `MoveOps` (chọn và chạy đòn), `RipOps` (giật địa hình), `BossScript` (đồ nghề cho đòn) |
| `boss/boss_pilot.js` | `boss`: `PilotOps`, component `BossPilot` · `client`: `PlayerController` · `bossview`: thẻ và tay người lái |
| `bridges/boss-pixel` | không cần nữa: module `boss` gọi thẳng `matter`, `actors`, `elements` |

Mỗi boss: số và chữ vào `boss/Resources/Battle/Bosses/<id>.json`, cơ chế vào `boss/Bosses/<Lớp>Script.cs` và `<Lớp>Moves.cs`, hình vào `bossview/Painters/<Lớp>Painter.cs`.

| JavaScript | Boss | Lớp |
|---|---|---|
| `boss_nhen_re_co_thu.js` | Nhện Rễ Cổ Thụ | `Spider` |
| `boss_bach_tuc_co_xuong.js` | Bách Túc Cổ Xương | `Centipede` |
| `boss_coc_hut_khi_ap.js` | Cóc Hút Khí Áp | `Toad` |
| `boss_cu_hanh_co_co.js` | Cự Hành Cổ Cơ | `Walker` |
| `boss_cu_thu_co_thanh.js` | Cự Thú Cổ Thành | `Titan` |
| `boss_dan_dao_trung.js` | Đàn Đao Trùng | `BladeSwarm` |
| `boss_dan_giac_phong.js` | Đàn Giác Phong | `HornetSwarm` |
| `boss_lo_co_nham_tuong.js` | Lò Cổ Nham Tượng | `Furnace` |

Thân giải phẫu tách làm hai: `anatomy` là engine cơ thể, `embody` là phần gắn cơ thể vào võ sĩ. Trong `anatomy`, trạng thái nằm ở `Data/`, số liệu ở `Model/` và JSON, cơ chế ở các lớp `…Ops`.

| JavaScript | C# |
|---|---|
| `be.core.js`, `be.materials.js`, `be.anatomy.js` | `skeleton.json`, `tissues.json`, `builds.json`, `BodyDef` · `MicroGrid` · `BodyPlan`, `PartSculptor` (nặn một thể hình thành vi điểm ảnh), `HullOps` |
| `be.skeleton.js` | `SkeletonOps` (sức của khớp, bị đánh giật), `PoseOps`, `ArmPoseOps` (tư thế) |
| `be.locomotion.js` | `LocomotionOps` (một khung của cơ thể), `ContactOps`, `CollisionOps`, `WaterOps` |
| `be.balance.js`, `be.reflex.js` | `BalanceOps`, `ReflexOps` |
| `be.limb-control.js` | `LimbOps` (bốn chi theo chuột), `GripOps`, `ClimbOps` |
| `be.grasp.js` | `grasp.json` · `Holding/`: `GraspOps`, `HandOps`, `LiftOps`, `DragOps`, `LooseOps`; mỗi loại cầm được là một `HoldKind` |
| `be.biology.js`, `be.connectivity.js`, `be.physics.js` | `BiologyOps`, `ConnectivityOps`, `LoadOps`, `TissueOps`, `SlashOps`, `CrushOps`, `PieceOps` |
| `be.renderer.js` và phần vẽ rải trong các file khác | `bodyview`: `SkinPainter`, `LimbOverlay`, `BodyOverlay` |
| `be.rng.js`, `be.damage-adapter.js` | không cần: `IBodyHost` và `BodyDriver` làm việc đó |
| `bridges/body-pixel/body.pixel.js` | `embody`: `EmbodyWorld`, `BodyDriver`, `PixelBodyHost`, `BoxOps` |
| `hands.arbiter.js`, `input.pixel.js`, `keymap.js`, `strike.pixel.js` | `HandArbiter`, `ControlOps`, `ControlLatch` · `embody.json` · `StrikeOps` · phím nằm ở `client/Devices.cs` |
| `bridges/body-pixel/tests.J.js` | `EmbodyTests`, `ControlTests` |

Vũ khí cũng tách làm hai: `weapons` là engine vũ khí, `wield` đặt nó vào sân pixel và vào tay cơ thể.

| JavaScript | C# |
|---|---|
| `wp.blueprints.js` | `weapons.json`, `WeaponCatalog` |
| `wp.core.js` | `WeaponWorld`, `Weapon`, `ShapeOps` (cân nặng, trọng tâm, độ sắc, rìa) |
| `wp.forge.js` | `ForgeOps`, `ShapeOps` (tách mảnh) |
| `wp.combat.js` | `StrikeOps` (trúng, đỡ), `HoldOps` (chạm tường, cắm, chặt), `WearOps` (mòn, gãy, vỡ) |
| `wp.physics.js` | `FlightOps` |
| `wp.render.js` | `weaponview`: `WeaponPainter`, `WeaponOverlay` |
| `bridges/weapons-body` | `wield`: `WeaponKind` |
| `bridges/weapons-pixel`, `bridges/core-pixel` | `wield`: `PixelWeaponHost`, `WieldWorld` |
| `core/materials.js` · `world.js` · `entities.js`, `hits.js` · `ledger.js` | `materials.json` và mục `materials` của `weapons.json` · `IWeaponHost` · `IWeaponHost.Targets`, `Deliver` · `WeaponWorld.Dust` |
| `apps/weaponlab` | `wield`: `ForgeBench` · `client`: `ForgePanel` |
| `weapons.unit.js`, `bridges/weapons-pixel/tests.W.js` | `WeaponTests`, `WieldTests` |

## Làm sao biết là khớp

Bản JS ghi lại 98 trận, tổng 86.630 khung: các bài thử của bản JS, trận bot, và người chơi bấm loạn ở cả năm hệ. Bản C# nhận đúng đầu vào đó, và sau **mỗi khung** toàn bộ trạng thái phải trùng từng bit: từng ô lưới, nhiệt, hạt, khối, máu, tay, dây leo, đạn, bộ sinh ngẫu nhiên.

Boss thì ngặt hơn: bản C# tự dựng lại trận từ đầu bằng chế độ Đánh boss, rồi phải giống bản JS ở mọi khung, gồm cả chân, tay, đòn, pha và câu chữ trên thẻ máu. Mỗi con có 20 trận: đứng yên, người bấm loạn, bot đánh, người lái boss, ép ra đủ mọi đòn, chụp giằng co khối nó đang cầm, đòn nặng đủ năm hệ và đá chắn đường. Nhện Rễ, Cóc và Cự Thú có thêm vài trận dựng đúng những tình huống hiếm mà bấm loạn không gặp. Tổng 165 trận, 303.580 khung, đều khớp. Để gói nhẹ, `dotnet/golden` chỉ kèm 53 trận; ghi lại đủ bộ bằng `node tools/golden-recorder/record.js boss`.

Thân giải phẫu so ở hai mức, cũng sau mỗi khung và từng bit:

- **Cơ thể chạy một mình** trên một thế giới mẫu: đi, chạy, leo, bị đánh lúc đang leo, đấm, đá, nắm ném, gồng, thương tích, và trộn hết. 10 kịch bản × 25 hạt giống, 270.000 khung. So từng vi điểm ảnh của từng đoạn thân, từng khớp, bàn chân, chỗ bám, vật đang cầm.
- **Trong trận thật** trên lưới pixel, với người chơi bấm loạn cả bốn chi lẫn phép: bot đánh nhau, chết, đấu tay đôi, đấm, đá, bốc ném, leo, niệm, bị hất, đánh boss. 10 kịch bản × 3 hạt giống, 38.700 khung. So thêm cả lưới, võ sĩ và trí nhớ của trọng tài hai bàn tay.

Tất cả 280 cảnh đều khớp; `dotnet/golden` kèm 20 cảnh. Những nhánh mà bấm loạn không chạm tới thì đọc đối chiếu bằng mắt.

Vũ khí cũng hai mức như thế:

- **Chạy một mình**: rơi, ném, cầm vung, chặt và cắm, mòn và gãy. 5 kịch bản × 60 hạt giống, 150.000 khung. So từng ô vi, từng vụn.
- **Trong trận thật**: người chơi nhặt, vung, đâm, ném, cầm hai tay, rút vũ khí cắm, rèn từ đất đá, bị ném vào người, đánh boss. 5 kịch bản × 6 hạt giống, 39.600 khung. So thêm mọi thứ của trận có thân.

Tất cả 330 cảnh đều khớp; `dotnet/golden` kèm 10 cảnh.

Mọi vết kèm theo đều khớp trên .NET 8 và trên Mono.

Các vết dùng bản JSON đóng băng ở `dotnet/golden/content`, nên chỉnh số trong game không làm chúng đỏ; chúng chỉ canh *mã*. Thêm một trường bắt buộc vào Model thì bổ sung cả ở bản đóng băng.

Bản JS có đổi thì ghi lại vết (cần Node; 98 trận đầu khoảng 10 phút, trọn bộ boss khoảng 1 giờ):

```
node tools/golden-recorder/record.js "^(?!boss)"   98 trận đầu, vào dotnet/golden
node tools/golden-recorder/record.js human-lam     chỉ các vết có tên khớp
node tools/golden-recorder/record.js boss-nhen-re  một con boss, thêm DETAIL=1 để biết lệch ở phần nào
node tools/golden-recorder/record-body.js          cơ thể chạy một mình (nửa phút)
node tools/golden-recorder/record-embody.js        trận có thân giải phẫu và trận có vũ khí (4 phút); SEEDS=3 để ghi nhiều hạt giống
node tools/golden-recorder/record-weapons.js       vũ khí chạy một mình (vài giây)
```

Vết nào lệch: `dotnet run -c Release --project Battle.Tests -- dump tên_vết thư_mục` ghi trạng thái C# ở khung lệch ra chữ. Chạy `record.js` với `DUMP=tên_vết@khung` để có bản JS cùng khung, rồi so hai file.

## Khác bản JS ở đâu

**Lỗi đã sửa trong bản C#**

- *Hỏa Cầu không khoét được hố.* Hàm `carve` của bản JS chỉ đào khi bán kính là số nguyên; bán kính tính theo lực tích hầu như luôn lẻ nên mảng bị đọc ở chỉ số lẻ và không ô nào bị đào.
- *Dây leo ở mép trái bản đồ* nhìn nhầm sang ô ở mép phải của hàng trên.

  Hai lỗi này bật tắt bằng `"jsParity"` trong `rules.json`. Game để `false` (đã sửa). Bản dữ liệu đóng băng của các vết để `true`, vì phải bắt chước bản JS mới so được.

- *Dây leo biến mất.* Dây trói cùng lúc một vật nhấc được và một vật bất động (nền móng, dung nham) thì khối lượng bằng vô hạn, toạ độ dây thành `NaN` và cả dây biến mất. Nằm ở `moc.step.js`, dòng tính `iy += arch * (s.boundMass / …)`.
- *Bị boss giam mà vùng vẫy trễ một khung.* Bản JS so phím của khung này với khung trước khi phím khung này chưa được đọc.
- *Boss chết mà không buông đồ.* Bách Túc chết thì chuỗi xương vẫn treo lơ lửng, Cự Hành chết thì chân vẫn đứng: lúc gọi `onHurt` máu chưa bị trừ nên mã dọn dẹp không bao giờ chạy. Bản C# có sự kiện `Died()`.
- *Sỏi do Cóc phun mang hệ `stone`*, tên không có trong bảng hệ. Bản C# dùng hệ Đất.
- *Cóc ngậm người mà không bao giờ nhổ văng.* Trạng thái bị ngậm hết đúng khung mà đồng hồ nhổ về 0, và mã xét trạng thái trước, nên con mồi tự thoát. Bản C# cho trạng thái dài hơn 0,1 giây: đứng yên thì bị nhổ văng, vùng vẫy thì vẫn thoát sớm.

Bản JS vẫn còn các lỗi trên. Công cụ ghi vết vá năm lỗi sau trong bộ nhớ lúc ghi (`load.js`), không đụng vào file nào.

**Thân giải phẫu: chỗ bản JS chơi không được thì bản C# chơi được**

Bản dữ liệu đóng băng của các vết tắt hết những khác biệt này, nên phép so vẫn đúng từng bit.

- *Hết hơi là liệt.* Sức của khớp nhân thẳng với hơi thở, nên còn dưới ba phần mười hơi thì hai tay bị coi là "hỏng", tắt luôn phép, và hai chân khuỵu tại chỗ. Cho một người máy bấm loạn mọi phím thì nó mất cả hai tay suốt 63% trận, phần lớn lúc máu còn trên một nửa. Nay hết sạch hơi vẫn còn 60% sức (`breathless` trong `skeleton.json`): yếu và chậm, nhưng đứng được và niệm được.
- *Loạng choạng mà vẫn giữ phím đi tới thì đứng lảo đảo mãi.* Phím A D lúc đó bị hiểu là nghiêng người, mà còn nghiêng thì không bao giờ vững lại. Nay chỉ nghiêng khi nó giúp gượng lại.
- *Ngã rồi không dậy được.* Giữ W cùng với A hoặc D thì cơ thể cứ lăn mãi; chỉ giữ W thì phải tự bấm thêm một tay xuống nền. Nay giữ W là dậy, khoảng 2,5 giây.
- *Lướt là ngã.* Cú lướt của kit bị coi như bị ai xô, nên cả năm hệ đều ngã sấp và trượt dài. Nay đó là tự lao đi: đi xa gần bằng võ sĩ hộp và vẫn đứng.
- *Vụn rơi trúng người là nhấc cả người lên.* Ô đất đá nào chạm vai, đầu hay đùi cũng bị coi là nền để đứng: vừa bổ rìu vào tường vừa đi tới thì trôi lên tận đỉnh tường, sỏi đổ xuống đầu thì bật lên 25–35 ô, tấm đá rộng sập xuống thì người lọt xuống dưới sàn và kẹt luôn ở đó. Nay vụn rời không đỡ được người (`CellGrid.IsDebris`), người đứng thẳng chỉ bước lên bậc thấp (`onlyLowSteps` trong `skeleton.json`). Bị vùi thì nhảy vài cái là chui ra.
- *Trần thấp hơn 25 ô là kẹt*, vì chỗ dò mặt đất lấy nhầm trần làm nền. Nay hầm cao 18 ô vẫn đi qua được.
- *Giáp đá và kháng hệ chỉ che máu, không che thân.* Nay vết thương tính theo phần sát thương lọt qua được.
- *Giáp đá húc, nện, phá tường* không chạy khi có thân. Nay có.
- *Chi đứt và xác treo lơ lửng.* Nay rơi xuống, nằm lại và được vẽ. Hết máu thì cả người gục thành xác.
- *Đất trong tay biến mất hoặc kẹt giữa trời* khi người cầm thả đất vừa cạy hay chết. Nay trả đủ từng ô về sân.
- *Bot có thân đứng chôn chân trước tường thấp*, vì cơ thể nhảy thấp hơn. Nay mắc lại gần một giây thì nhảy và lướt qua.
- Đổi nhân vật giữa trận thì đổi cả thể hình; bia tập nát thì mọc thân mới sau 2,5 giây; thân bị khối chở đi thì hai bàn chân đi cùng.

**Vũ khí**

Mã dọn dẹp và phép nhân bản của bản JS sót vài chỗ; công cụ ghi vết vá các lỗi này trong bộ nhớ (`load-weapons.js`, `load-body.js`):

- *Người cầm chết hay đổi nhân vật thì vũ khí treo giữa trời mãi.* Nay rơi xuống.
- *Rèn từ đất đá mà gặp ô có người đứng lên thì mất luôn những ô đã lấy.* Nay trả lại hết rồi mới báo không rèn được.
- *Mảnh gãy chỉ còn một ô vi thì biến mất cùng chất của nó.* Nay chất đó về sổ bụi.
- *Vũ khí gãy ngay trên tay thì mảnh văng ra vẫn bị coi là đang cầm.* Nay là một vật rời.

Những khác biệt dưới đây là cố ý, và tắt khi so với bản JS:

- *Buông vũ khí thì nó rơi trúng chính mình*: thả một cây búa trước mặt mất 22 máu. Nay vũ khí mình vừa buông không làm mình đau, vẫn trúng người khác.
- *Nắm vũ khí đang cắm rồi bỏ đi thì tay kéo dài mãi*, có lúc cách cả 47 ô. Nay quá tầm tay là tuột.

Bản JS chỉ có vũ khí trong trang WeaponLab. Bản C# có lò rèn ở mọi chế độ, và một nút để đầu ván có sẵn vũ khí trên sân. Bot của cả hai bản đều không dùng vũ khí.

**Tốc độ di chuyển khi có thân.** Cơ thể đi chậm và nhảy thấp hơn võ sĩ hộp: 37–39 so với 104–120 ô mỗi giây (chạy nhanh 53–56), nhảy cao 16–21 so với 46–56 ô. Đó là số của bản JS và được giữ nguyên, nên trận có thân dài hơn: bốn bot đánh xong một ván trong khoảng 21 giây, với hộp là 14 giây.

**Sửa lỗi Hỏa Cầu có làm lệch cân bằng không?** Đã đo bằng 360 trận bot đấu bot (mọi cặp, ba sân, đổi bên). Tỉ lệ thắng trước và sau khi sửa:

| | Viêm | Phong | Lam | Diệp | Thạch |
|---|---|---|---|---|---|
| Như bản JS | 76,4% | 69,4% | 56,9% | 30,9% | 16,3% |
| Đã sửa | 74,3% | 74,3% | 54,2% | 31,9% | 15,3% |

Không hệ nào lệch quá 5 điểm, nên giữ nguyên mọi con số. Bảng này đo với võ sĩ hộp. Khoảng cách giữa các hệ có sẵn từ bản JS. Bot cầm Thạch và Diệp chưa khéo nên hai hệ này thấp hơn lúc người chơi; đừng chỉnh số chỉ theo bảng này. Đo lại bất cứ lúc nào bằng `Battle.Balance`.

Với thân giải phẫu thì chênh hơn (240 trận): Viêm 90,6% · Phong 63,5% · Lam 39,6% · Diệp 37,5% · Thạch 18,8%. Cơ thể chậm chân nên bot khó chạy khỏi lửa; vết bỏng chỉ góp một phần nhỏ: ở lần đo trước, tắt hẳn bỏng chỉ kéo Viêm từ 93,8% xuống 90%. Chưa chỉnh con số nào. Đo bằng `Battle.Balance -- 4 --body`.

**Khác về cách tổ chức, không đổi kết quả**

- Tia lửa, bụi, rung màn có nguồn ngẫu nhiên riêng. Bản JS rút chung một dòng với mô phỏng, nên tắt hiệu ứng là đổi luôn diễn biến trận. Công cụ ghi vết cũng tách như vậy.
- 48 con trùng của Đàn Đao Trùng không va chạm với gì, nên chúng sống trong phần vẽ (`BladeSwarmPainter`), không nằm trong trạng thái trận đấu. 48 con Giác Phong thì ngược lại, con nào cũng là mô phỏng thật.
- Vài số có trong cấu hình boss JS mà mã không đọc tới (`whipDmg` của Bách Túc, `ventDmg` của Lò Cổ) thì không chuyển. Số `dropAt` của Cự Thú mang hai nghĩa nên tách thành `dropAt` và `crashAt`.
- Hit-stop và quay chậm nằm ở `GameLoop`, ngoài mô phỏng.
- Trường `mass` trong `defineShot` của bản JS không được đọc ở đâu nên không chuyển.
- Người chơi gục thì bàn tay phép vẫn theo con trỏ như mọi bàn tay khác; bản JS để riêng nó đứng lại. Không ai nhìn thấy.

## Chưa chuyển

| Phần | Cỡ bản JS | Ghép vào đâu |
|---|---|---|
| Vẽ trọng tâm, điểm cầm, điểm đánh của vũ khí; bảng mấy đòn gần nhất (trang WeaponLab) | | Để soi lỗi thôi. Cần thì thêm vào `WeaponOverlay`: `Weapon.Com`, `Front`, `Back`, `StrikePoints` đều đọc được |
| Trang lab của boss (bảng số liệu sống, các nút Đạo diễn) | | Chưa có giao diện. Hàm thì đã có: `BossWorld.Trigger`, `CutLeg`, `CutToDrop`, `RegrowAll`, và `Battle.Preview -- boss … --move tên_đòn` |
| Boss Nhện nhúng đời cũ (`bosses/boss.nhen.js`) | 845 dòng | Không chuyển: Boss Engine đã có bản mới |
| Trang test và trung tâm test (`hub`, `apps`, `lab`, `engines/body/lab`) | | Không chuyển: thay bằng Test Runner và `dotnet` |
| Động từ `transform`, `buff`; hình `ring`, `column`, `box` của `sk.verbs.js` | | Chưa ai dùng. Cần thì thêm vào `EffectBag` và `Effects` |
| Ô nhớ cảnh Sandbox lưu xuống máy | | Mới có F5, F9 trong phiên chơi |

Không còn engine nào của bản JS chưa chuyển. Việc nên làm tiếp là việc mới, bản JS cũng chưa có: bot biết nhặt và dùng vũ khí, cân bằng lại năm hệ khi có thân, âm thanh.

## Bẫy khi chuyển thêm mã JS

Những chỗ sau đã làm lệch kết quả lúc chuyển. Gặp lại thì dùng đúng hàm thay thế:

| JavaScript | C# |
|---|---|
| `Math.sin`, `cos`, `atan2`, `pow`, `hypot`, `round`, `floor` | `DMath.*`. `Math.Round` của C# làm tròn về số chẵn, `Math.Sin` lệch bit cuối giữa các máy |
| `a \|\| b` với số (0 và `NaN` cũng bị thay) | `DMath.Or(a, b)` |
| `Float32Array` | `float[]`, hoặc ép `(float)` ngay lúc ghi |
| `x \| 0`, `x >> 0` | ép `(int)` sau khi chắc số nằm trong khoảng |
| Nhiều `rnd()` trong một biểu thức | giữ đúng thứ tự gọi, tách ra từng dòng |
| `array.sort` | sắp xếp ổn định (`StableSort`). `Array.Sort` của C# không ổn định |
| Duyệt `Set`, `Map` | danh sách giữ thứ tự thêm vào |
| `for (…; k < n * 8; …)` với `n` đổi trong vòng lặp | giữ điều kiện tính lại mỗi vòng |
| Đọc mảng ngoài biên ra `undefined` | kiểm biên, viết rõ nhánh |

## Hiệu năng

Bốn bot, sân Đấu trường gốc, hạt giống 3, 3.600 khung, đo trên cùng một máy:

| | Mô phỏng mỗi khung | Vẽ mỗi khung |
|---|---|---|
| JavaScript (Node 22), võ sĩ hộp | 3,2–3,5 ms | |
| C# trên .NET 8, võ sĩ hộp | 0,8–1,0 ms | 0,7–0,9 ms |
| C# trên .NET 8, bốn thân giải phẫu | 1,4 ms | 1,0 ms |
| C# trên Mono 6.8 (loại máy ảo Unity Editor dùng), võ sĩ hộp | 1,3–1,5 ms | 1,3–1,6 ms |
| C# trên Mono 6.8, bốn thân giải phẫu | 2,8 ms | 2,2 ms |

Đánh boss với hai thân giải phẫu, tuỳ con: mô phỏng 0,9–1,4 ms và vẽ 0,9–2,3 ms trên .NET; trên Mono là 1,5–2,4 ms và 1,8–5,1 ms, nặng nhất là lúc vẽ Cự Hành Cổ Cơ. Mười hai vũ khí bị ném đi ném lại không ngừng chỉ thêm 0,03 ms mô phỏng mỗi khung trên .NET và 0,06 ms trên Mono. Đo lại bằng `Battle.Tests -- bench`.

Một khung 60 Hz có 16,7 ms. Hai phần nặng nhất là `StructureSystem` và `CellSystem`, mỗi phần khoảng 0,4 ms trên .NET; bốn cơ thể cộng lại cũng chừng đó. Khi cần nhanh hơn nữa thì chuyển riêng `CellSystem` sang Burst: nó chỉ đọc ghi mảng phẳng, không đụng tới thực thể.

## Khi xuất ra máy khác

Phép cộng nhân gộp (FMA) của bộ dịch C++ có thể làm lệch bit cuối trên IL2CPP cho ARM (Android, iOS, Mac chip Apple). Một máy chơi một mình thì không sao. Trước khi làm chơi mạng giữa các loại máy, chạy `GoldenTests` trên đúng loại máy đó; đỏ thì tắt nó bằng cờ trình dịch `-ffp-contract=off`, đặt qua `PlayerSettings.SetAdditionalIl2CppArgs`.
