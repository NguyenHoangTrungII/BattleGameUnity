using System;
using System.Collections.Generic;
using Battle.Model;

namespace Battle.Bosses
{
    /// <summary>Đọc một file boss JSON. Trường nào không ghi thì lấy mặc định trong BossDef; trường lạ thì báo lỗi kèm đúng chỗ.</summary>
    static class BossReader
    {
        public static BossDef Read(Json j, GameModel model, int characterIndex, int firstStatus,
            Func<NumberTable, ArmorRule, BossNumbers> numbers)
        {
            var d = new BossDef
            {
                Id = j.Str("id"),
                Name = j.Str("name"),
                Short = j.Str("short", ""),
                HudName = j.Str("hudName"),
                Description = j.Str("desc", ""),
                SlotColor = j.Color("slotColor"),
                PilotReach = j.Num("pilotReach", 150)
            };
            d.Character = model.ReadCharacter(j["character"], characterIndex);
            Json size = j["size"];
            d.W = size.Num("w");
            d.H = size.Num("h");
            size.Done();
            d.Statuses = Statuses(j.Find("statuses"), firstStatus);
            ReadArmor(j.Find("armor"), d.Armor);
            d.Land = Land(j.Find("land"));
            d.Moves = Moves(j["moves"]);
            d.Limbs = Limbs(j.Find("limbs"), model);
            ReadBody(j.Find("body"), d);
            d.Phases = Phases(j.Find("phases"));
            d.Difficulties = Difficulties(j, d, numbers);
            Json ai = j["ai"];
            d.FirstDelay = ai.Num("firstDelay", 1.1);
            d.CancelCooldown = ai.Num("cancelCooldown", .4);
            var rules = new List<RuleDef>();
            foreach (Json r in ai["rules"].Items)
            {
                rules.Add(new RuleDef { Move = MoveAt(d, r["move"]), Below = r.Num("below", double.NaN), When = r.Str("when", "") });
                r.Done();
            }
            d.Rules = rules.ToArray();
            ai.Done();
            d.Controls = Controls(j.Find("controls"), d);
            Json t = j.Find("text");
            if (t != null)
            {
                d.Text = new BossText
                {
                    Falling = t.Str("falling", d.Text.Falling),
                    Stagger = t.Str("stagger", d.Text.Stagger),
                    Defeated = t.Str("defeated", d.Text.Defeated),
                    PlayerDown = t.Str("playerDown", d.Text.PlayerDown)
                };
                t.Done();
            }
            ReadLook(j.Find("look"), d.Look);
            Json tips = j.Find("tips");
            if (tips != null)
                foreach (KeyValuePair<string, Json> kv in tips.Members)
                    if (Enum.TryParse(kv.Key, true, out Element e)) d.Tips[e] = kv.Value.AsString();
                    else throw kv.Value.Error("không có hệ '" + kv.Key + "'");
            var notes = new List<BossNote>();
            if (j.Find("notes") != null)
                foreach (Json n in j["notes"].Items)
                {
                    notes.Add(new BossNote { Title = n.Str("title"), Text = n.Str("text") });
                    n.Done();
                }
            d.Notes = notes.ToArray();
            j.Done();
            return d;
        }

        static MoveDef MoveAt(BossDef d, Json j)
        {
            foreach (MoveDef m in d.Moves)
                if (m.Id == j.AsString()) return m;
            throw j.Error("không có đòn '" + j.AsString() + "'");
        }

        static StatusDef[] Statuses(Json a, int first)
        {
            if (a == null) return Array.Empty<StatusDef>();
            var r = new StatusDef[a.Items.Count];
            for (int k = 0; k < r.Length; k++) r[k] = GameModel.ReadStatus(a.Items[k], (Status)(first + k));
            return r;
        }

        static MoveDef[] Moves(Json j)
        {
            var list = new List<MoveDef>();
            foreach (KeyValuePair<string, Json> kv in j.Members)
            {
                Json m = kv.Value;
                list.Add(new MoveDef
                {
                    Id = kv.Key,
                    Index = list.Count,
                    Label = m.Str("label", kv.Key),
                    Tell = m.Str("tell", ""),
                    Fail = m.Str("fail", ""),
                    MeterLabel = m.Str("meterLabel", ""),
                    Ring = m.Num("ring", 0),
                    Arms = m.Bool("arms"),
                    Range = m.Num("range", double.NaN)
                });
                m.Done();
            }
            return list.ToArray();
        }

        static PhaseDef[] Phases(Json a)
        {
            if (a == null) return Array.Empty<PhaseDef>();
            var list = new List<PhaseDef>();
            foreach (Json p in a.Items)
            {
                list.Add(new PhaseDef
                {
                    Id = p.Str("id"),
                    Label = p.Str("label"),
                    Below = p.Num("below"),
                    Tempo = p.Num("tempo", double.NaN)
                });
                p.Done();
            }
            for (int k = 1; k < list.Count; k++)
                if (list[k].Below <= list[k - 1].Below) throw a.Error("pha phải xếp từ ngưỡng thấp lên cao");
            return list.ToArray();
        }

        static DifficultyDef[] Difficulties(Json j, BossDef d, Func<NumberTable, ArmorRule, BossNumbers> numbers)
        {
            Json shared = j["numbers"];
            var list = new List<DifficultyDef>();
            foreach (KeyValuePair<string, Json> kv in j["difficulties"].Members)
            {
                Json q = kv.Value;
                var table = new NumberTable("Bosses/" + d.Id + ".json ▸ numbers (" + kv.Key + ")");
                foreach (KeyValuePair<string, Json> n in shared.Members) table.Set(n.Key, n.Value.AsNumber());
                Json own = q.Find("numbers");
                if (own != null)
                    foreach (KeyValuePair<string, Json> n in own.Members) table.Set(n.Key, n.Value.AsNumber());
                list.Add(new DifficultyDef
                {
                    Id = kv.Key,
                    Label = q.Str("label"),
                    Hp = q.Num("hp"),
                    Tempo = q.Num("tempo", double.NaN),
                    TempoMul = q.Num("tempoMul", 1),
                    RegrowCap = q.Num("regrowCap", double.NaN),
                    Numbers = numbers(table, d.Armor)
                });
                table.Done();
                q.Done();
            }
            if (list.Count == 0) throw j.Error("cần ít nhất một độ khó");
            return list.ToArray();
        }

        static ControlDef[] Controls(Json j, BossDef d)
        {
            var list = new List<ControlDef>();
            if (j == null) return list.ToArray();
            foreach (KeyValuePair<string, Json> kv in j.Members)
            {
                Json c = kv.Value;
                if (!Enum.TryParse(kv.Key, true, out BossButton b)) throw c.Error("không có nút '" + kv.Key + "'");
                Json m = c.Find("move");
                var x = new ControlDef
                {
                    Button = b,
                    Label = c.Str("label"),
                    Hint = c.Str("hint", ""),
                    Fail = c.Str("fail", ""),
                    Move = m == null ? null : MoveAt(d, m),
                    Pick = c.Str("pick", "")
                };
                if (x.Move == null == (x.Pick == ""))
                    throw c.Error("cần đúng một trong hai: 'move' (tên đòn) hoặc 'pick' (tên hàm chọn đòn)");
                list.Add(x);
                c.Done();
            }
            return list.ToArray();
        }

        static void ReadArmor(Json j, ArmorRule a)
        {
            if (j == null) return;
            a.Super = j.Bool("superArmor", true);
            a.KnockMin = j.Num("knockMin", a.KnockMin);
            a.ThreatDecay = j.Num("threatDecay", a.ThreatDecay);
            a.Guard = j.Num("guard", 1);
            a.ChipVulnerable = j.Bool("chipVuln");
            j.Done();
        }

        static LandRule Land(Json j)
        {
            if (j == null) return null;
            var l = new LandRule();
            l.Speed = j.Num("speed", l.Speed);
            l.Stun = j.Num("stun", l.Stun);
            l.DamageFrom = j.Num("dmgFrom", l.DamageFrom);
            l.DamagePer = j.Num("dmgPer", l.DamagePer);
            l.DamageMax = j.Num("dmgMax", l.DamageMax);
            l.DamageMin = j.Num("dmgMin", l.DamageMin);
            l.Shake = j.Num("shake", l.Shake);
            l.RingR = j.Num("ringR", l.RingR);
            l.Immune = j.Num("immune", 0);
            l.Once = j.Bool("once");
            l.Sparks = j.Int("sparkN", l.Sparks);
            l.SparkRgb = j.Color("spark", l.SparkRgb);
            l.RingRgb = j.Color("ring", l.RingRgb);
            string el = j.Str("element", "neutral");
            if (!Enum.TryParse(el, true, out l.Element)) throw j.Error("không có hệ '" + el + "'");
            j.Done();
            return l;
        }

        static void ReadBody(Json j, BossDef d)
        {
            BodyRule b = d.Body;
            bool legs = false;
            foreach (LimbDef l in d.Limbs) legs |= l.Supports;
            string mode = j == null ? "" : j.Str("mode", "");
            b.Hangs = mode == "" ? legs : mode == "hang";
            if (b.Hangs && !legs) throw j.Error("body.mode \"hang\" cần ít nhất một nhóm chân");
            b.Steer = b.Hangs ? "A D W S: dời chỗ rình" : "A D: đi";
            if (j == null) return;
            b.Steer = j.Str("steer", b.Steer);
            Json h = j.Find("hang");
            Json f = j.Find("fall");
            Json w = j.Find("walk");
            if (h != null)
            {
                b.Stiffness = h.Num("stiffness", b.Stiffness);
                b.PerLimb = h.Num("perLimb", b.PerLimb);
                b.MaxVx = h.Num("maxVx", b.MaxVx);
                b.MaxVy = h.Num("maxVy", b.MaxVy);
                b.HangResponse = h.Num("response", b.HangResponse);
                b.StunDamp = h.Num("stunDamp", b.StunDamp);
                b.PilotSpeed = h.Num("pilotSpeed", b.PilotSpeed);
                b.PilotLead = h.Num("pilotLead", b.PilotLead);
                Json area = h.Find("area");
                if (area != null)
                {
                    b.AreaX0 = area.Num("x0");
                    b.AreaX1 = area.Num("x1");
                    b.AreaY0 = area.Num("y0");
                    b.AreaY1 = area.Num("y1");
                    area.Done();
                }
                h.Done();
            }
            if (f != null)
            {
                b.GroundDrag = f.Num("groundDrag", b.GroundDrag);
                b.AirDrag = f.Num("airDrag", b.AirDrag);
                f.Done();
            }
            if (w != null)
            {
                b.Gain = w.Num("gain", b.Gain);
                b.WalkSpeed = w.Num("speed", b.WalkSpeed);
                b.WalkResponse = w.Num("response", b.WalkResponse);
                w.Done();
            }
            j.Done();
        }

        static void ReadLook(Json j, BossLook l)
        {
            if (j == null) return;
            l.Tell = j.Color("tell", l.Tell);
            Json r = j.Find("rip"), h = j.Find("hud");
            if (r != null)
            {
                l.RipRing = r.Color("ring", l.RipRing);
                l.RipDust = r.Color("dust", l.RipDust);
                r.Done();
            }
            if (h != null)
            {
                l.Accent = h.Color("accent", l.Accent);
                l.Alert = h.Color("alert", l.Alert);
                l.Hp = h.Color("hp", l.Hp);
                l.HpAlert = h.Color("hpAlert", l.HpAlert);
                l.Ok = h.Color("ok", l.Ok);
                l.HudTell = h.Color("tell", l.HudTell);
                l.Pip = h.Color("pip", l.Pip);
                l.PipFertile = h.Color("pipFertile", l.PipFertile);
                h.Done();
            }
            j.Done();
        }

        // ---------------------------------------------------------------- chi
        static LimbDef[] Limbs(Json j, GameModel model)
        {
            var list = new List<LimbDef>();
            var roots = new List<(LimbDef arm, Json from)>();
            if (j == null) return list.ToArray();
            bool[] Set(string[] keys, Json at)
            {
                var a = new bool[model.Materials.Count];
                foreach (string k in keys)
                    a[model.Materials.Has(k) ? model.Materials.IdOf(k) : throw at.Error("không có chất '" + k + "'")] = true;
                return a;
            }
            foreach (KeyValuePair<string, Json> kv in j.Members)
            {
                Json g = kv.Value;
                string role = g.Str("role"), material = g.Str("material");
                if (role != "support" && role != "manipulator") throw g.Error("role phải là support hoặc manipulator");
                var l = new LimbDef
                {
                    Id = kv.Key,
                    Supports = role == "support",
                    Label = g.Str("label"),
                    Unit = g.Str("unit", role == "support" ? "chân" : "tay"),
                    HudTag = g.Str("hudTag", ""),
                    Panel = g.Str("panel", "")
                };
                if (!l.Supports) l.Width = 4;
                l.Material = model.MaterialAt(g["material"]);
                l.Conducts = Set(g.Find("conduct") == null ? new[] { material } : g.Strings("conduct"), g);
                double[] sides = g.Numbers("sides");
                if (sides != null)
                {
                    l.Sides = new int[sides.Length];
                    for (int k = 0; k < sides.Length; k++) l.Sides[k] = (int)sides[k];
                }
                if (g.Find("sideNames") != null) l.SideNames = g.Strings("sideNames");
                l.RootRadius = g.Num("rootRadius", l.RootRadius);
                Json w = g.Find("width");
                if (w != null && w.IsObject)
                {
                    l.Width = w.Int("base");
                    l.WidthFertile = w.Int("fertile");
                    w.Done();
                }
                else if (w != null) l.Width = l.WidthFertile = (int)w.AsNumber();
                Json b = g.Find("burn");
                if (b != null)
                {
                    l.Burns = true;
                    l.BurnInto = model.MaterialAt(b["into"]);
                    l.BurnCells = b.Num("cells");
                    l.BurnHeat = b.Num("heat");
                    b.Done();
                }
                Json look = g.Find("look");
                if (look != null)
                {
                    l.CutRgb = look.Color("cut", l.CutRgb);
                    l.CutRingRgb = look.Color("cutRing", l.CutRingRgb);
                    l.KneeRgb = look.Color("knee", l.KneeRgb);
                    l.KneeFertileRgb = look.Color("kneeFertile", l.KneeFertileRgb);
                    l.FootRgb = look.Color("foot", l.FootRgb);
                    l.BurnRgb = look.Color("burn", l.BurnRgb);
                    l.RegrowRgb = look.Color("regrow", l.RegrowRgb);
                    look.Done();
                }
                if (l.Supports) ReadLegs(g, l, model, Set);
                else
                {
                    Json from = ReadArms(g, l);
                    if (from != null) roots.Add((l, from));
                }
                g.Done();
                list.Add(l);
            }
            foreach ((LimbDef arm, Json from) in roots)
            {
                arm.RootFrom = list.FindIndex(x => x.Id == from.AsString());
                if (arm.RootFrom < 0 || !list[arm.RootFrom].Supports) throw from.Error("root.from phải là một nhóm chân");
            }
            return list.ToArray();
        }

        static void ReadLegs(Json g, LimbDef l, GameModel model, Func<string[], Json, bool[]> set)
        {
            l.AnchorOk = new bool[model.Materials.Count];
            l.AnchorScore = new double[model.Materials.Count];
            foreach (KeyValuePair<string, Json> a in g["anchors"].Members)
            {
                if (!model.Materials.Has(a.Key)) throw a.Value.Error("không có chất '" + a.Key + "'");
                byte m = model.Materials.IdOf(a.Key);
                l.AnchorOk[m] = true;
                l.AnchorScore[m] = a.Value.AsNumber();
            }
            l.Fertile = set(g.Find("fertile") == null ? Array.Empty<string>() : g.Strings("fertile"), g);
            Json at = g.Find("attach");
            Json knee = g.Find("knee");
            Json s = g.Find("search");
            Json reach = g.Find("reach");
            Json re = g.Find("regrow");
            Json guard = g.Find("rootGuard");
            Json ins = g.Find("insulate");
            double[] dy = null, lift = null;
            if (at != null)
            {
                l.AttachX = at.Num("dx", l.AttachX);
                dy = at.Numbers("dy");
                at.Done();
            }
            if (knee != null)
            {
                l.KneeBase = knee.Num("base", l.KneeBase);
                l.KneePerLength = knee.Num("perLen", l.KneePerLength);
                l.KneeMin = knee.Num("min", l.KneeMin);
                l.KneeMax = knee.Num("max", l.KneeMax);
                l.KneeOut = knee.Num("out", l.KneeOut);
                l.KneeUp = knee.Num("up", l.KneeUp);
                l.KneeSide = knee.Num("side", l.KneeSide);
                lift = knee.Numbers("lift");
                knee.Done();
            }
            if (s != null)
            {
                l.Rays = s.Numbers("rays") ?? l.Rays;
                l.RayFrom = s.Num("from", l.RayFrom);
                l.RayStep = s.Num("step", l.RayStep);
                l.DistanceCost = s.Num("distCost", l.DistanceCost);
                l.AngleCost = s.Num("angleCost", l.AngleCost);
                s.Done();
            }
            if (reach != null)
            {
                l.ReachSpawn = reach.Num("spawn", l.ReachSpawn);
                l.ReachRegrow = reach.Num("regrow", l.ReachRegrow);
                l.ReachStep = reach.Num("step", l.ReachStep);
                reach.Done();
            }
            if (re != null)
            {
                l.RegrowBare = re.Num("bare", l.RegrowBare);
                l.RegrowBurnt = re.Num("burnt", l.RegrowBurnt);
                l.RegrowRetry = re.Num("retry", l.RegrowRetry);
                l.RegrowLost = re.Num("lost", l.RegrowLost);
                l.RegrowMaxStagger = re.Num("maxStagger", l.RegrowMaxStagger);
                re.Done();
            }
            if (guard != null)
            {
                l.GuardR = guard.Num("r");
                l.GuardRegrow = guard.Num("regrow");
                l.GuardHold = guard.Num("hold", 0);
                guard.Done();
            }
            if (ins != null)
            {
                l.InsulateR = ins.Num("r");
                ins.Done();
            }
            IReadOnlyList<Json> slots = g["slots"].Items;
            if (slots.Count == 0) throw g.Error("nhóm chân cần ít nhất một slot");
            l.Slots = new LegSlot[slots.Count];
            for (int k = 0; k < slots.Count; k++)
            {
                Json q = slots[k], a = q["angle"];
                l.Slots[k] = new LegSlot
                {
                    Name = q.Str("name"),
                    AngleLeft = a.Num("L"),
                    AngleRight = a.Num("R"),
                    Ideal = q.Num("ideal"),
                    AvoidBelow = q.Num("avoidBelow", double.NaN),
                    AvoidBelowCost = q.Num("avoidBelowCost", 0),
                    AvoidAbove = q.Num("avoidAbove", double.NaN),
                    AvoidAboveCost = q.Num("avoidAboveCost", 0),
                    AttachY = dy != null && k < dy.Length ? dy[k] : 0,
                    KneeLift = lift != null && k < lift.Length ? lift[k] : 0
                };
                a.Done();
                q.Done();
            }
        }

        static Json ReadArms(Json g, LimbDef l)
        {
            l.Bow = g.Num("bow", l.Bow);
            string binds = g.Str("bindStatus", "");
            if (binds != "")
                l.Binds = Enum.TryParse(binds, true, out Status st) ? st : throw g.Error("không có trạng thái '" + binds + "'");
            Json root = g.Find("root");
            Json drop = g.Find("drop");
            Json cut = g.Find("interrupt");
            Json from = null;
            if (root != null)
            {
                from = root.Find("from");
                l.RootX = root.Num("dx", l.RootX);
                l.RootY = root.Num("dy", 0);
                root.Done();
            }
            if (drop != null)
            {
                double[] a = drop.Numbers("sever");
                double[] b = drop.Numbers("release");
                if (a != null)
                {
                    l.SeverKeep = a[0];
                    l.SeverFall = a[1];
                }
                if (b != null)
                {
                    l.ReleaseKeep = b[0];
                    l.ReleaseFall = b[1];
                }
                drop.Done();
            }
            if (cut != null)
            {
                l.InterruptCooldown = cut.Num("cd", l.InterruptCooldown);
                l.InterruptTell = cut.Str("tell", "");
                cut.Done();
            }
            return from;
        }
    }
}
