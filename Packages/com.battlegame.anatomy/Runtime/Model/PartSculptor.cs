using System;
using static Battle.Numerics.DMath;

namespace Battle.Anatomy
{
    /// <summary>
    /// Nặn hình từng đoạn thân từ thể hình: to nhỏ theo cơ, mỡ, xương, phổi; bên trong có xương, sụn, gân, tạng. Hai lượt: tô dáng ngoài,
    /// rồi đánh dấu mô bên trong. Bên sau tô sẫm hơn để phân biệt với bên trước.
    /// </summary>
    sealed class PartSculptor
    {
        readonly PartPlan _p;
        readonly BuildDef _b;
        readonly double _dens, _muscle, _fat, _bone, _lung, _boneExtra, _cx, _py;
        readonly double[] _tunic, _cloak, _skin, _boot, _trim;

        public PartSculptor(PartPlan part, BuildDef build)
        {
            _p = part;
            _b = build;
            _dens = part.Dens;
            _muscle = build.Muscle;
            _fat = build.Fat;
            _bone = build.Bone;
            _lung = build.Lung;
            _boneExtra = (_bone - 1.0) * 0.36;
            _cx = part.PivX;
            _py = part.PivY;
            bool back = Sides.Of(part.Def.Id) == Side.Back;
            _tunic = Tint(build.Tunic, back);
            _cloak = Tint(build.Cloak, back);
            _skin = Tint(build.Skin, back);
            _boot = Tint(build.Boot, back);
            _trim = Tint(build.Trim, back);
        }

        public void Sculpt()
        {
            switch (_p.Def.Id)
            {
                case PartId.Head: Head(); break;
                case PartId.Torso: Torso(); break;
                case PartId.Cloak: Cape(); break;
                case PartId.FrontUpperArm: case PartId.BackUpperArm: UpperArm(); break;
                case PartId.FrontForearm: case PartId.BackForearm: Forearm(); break;
                case PartId.FrontHand: case PartId.BackHand: Hand(); break;
                case PartId.FrontThigh: case PartId.BackThigh: Thigh(); break;
                case PartId.FrontShin: case PartId.BackShin: Shin(); break;
                default: Foot(); break;
            }
        }

        // ------------------------------------------------------------------------------------------------ cọ vẽ
        static double[] Tint(int rgb, bool dark)
        {
            var c = new double[] { rgb >> 16 & 255, rgb >> 8 & 255, rgb & 255 };
            if (!dark) return c;
            for (int k = 0; k < 3; k++) c[k] *= .74;
            return c;
        }

        /// <summary>Ô thế giới → vi điểm ảnh.</summary>
        double S(double v) => v * _dens;
        static double Sq(double v) => v * v;

        void Dot(double fx, double fy, byte layer, double[] color)
        {
            int x = Round(fx), y = Round(fy);
            if (x < 0 || x >= _p.W || y < 0 || y >= _p.H) return;
            int i = y * _p.W + x, shade = ((x * 17 + y * 31) & 15) - 7;
            _p.Layer[i] = layer;
            _p.R[i] = (byte)(int)Clamp(color[0] + shade, 0, 255);
            _p.G[i] = (byte)(int)Clamp(color[1] + shade, 0, 255);
            _p.B[i] = (byte)(int)Clamp(color[2] + shade, 0, 255);
        }

        void Ellipse(double cx, double cy, double rx, double ry, byte layer, double[] color)
        {
            for (int y = Floor(cy - ry); y <= Ceil(cy + ry); y++)
                for (int x = Floor(cx - rx); x <= Ceil(cx + rx); x++)
                    if (Sq((x - cx) / rx) + Sq((y - cy) / ry) <= 1) Dot(x, y, layer, color);
        }

        void Rect(double x0, double y0, double x1, double y1, byte layer, double[] color)
        {
            for (int y = Floor(y0); y <= Floor(y1); y++)
                for (int x = Floor(x0); x <= Floor(x1); x++) Dot(x, y, layer, color);
        }

        /// <summary>Đổi loại mô của các ô đã tô. Hàm trả về 0 = giữ nguyên.</summary>
        void Inside(Func<int, int, byte> tissueAt)
        {
            for (int y = 0; y < _p.H; y++)
                for (int x = 0; x < _p.W; x++)
                {
                    int i = y * _p.W + x;
                    if (_p.Layer[i] == Tissue.Empty) continue;
                    byte t = tissueAt(x, y);
                    if (t != 0) _p.Layer[i] = t;
                }
        }

        // ------------------------------------------------------------------------------------------------ đầu, mình, áo choàng
        void Head()
        {
            double cx = _cx, cy = _py - S(2.2);
            double[] skin = Tint(_b.Skin, false);
            double[] hair = Tint(_b.Hair, false);
            double[] light = Tint(_b.HairLight, false);
            double[] trim = Tint(_b.Trim, false);
            Rect(cx - S(.85), _py - S(1.1), cx + S(.85), _py + S(.55), Tissue.Skin, skin);
            Ellipse(cx, cy, S(2.0), S(2.18), Tissue.Skin, skin);
            for (int y = 0; y < _p.H; y++)
                for (int x = 0; x < _p.W; x++)
                {
                    double dx = (x - cx) / S(2.22);
                    double dy = (y - (cy - S(.35))) / S(2.32);
                    if (dx * dx + dy * dy <= 1 && (dy < -.05 || dx < -.3)) Dot(x, y, Tissue.Cloth, dy < -.45 ? light : hair);
                }
            Rect(cx - S(1.9), cy - S(1.0), cx + S(2.0), cy - S(.55), Tissue.Cloth, trim);
            Rect(cx + S(.6), cy - S(.2), cx + S(1.45), cy + S(.45), Tissue.Skin, new double[] { 20, 24, 38 });
            Dot(cx + S(1.05), cy, Tissue.Skin, Tint(_b.Eye, false));

            Inside((x, y) => {
                double adx = Abs(x - cx);
                if (Sq((x - cx) / S(.95)) + Sq((y - (cy - S(.25))) / S(1.02)) <= 1) return Tissue.Brain;
                if (adx <= S(.38 * _bone) && y >= _py - S(1.3) && y <= _py + S(.55)) return Tissue.Spine;
                if (adx > S(.38 * _bone) && adx <= S(.74) && y >= _py - S(1.05) && y <= _py + S(.45)) return Tissue.Tendon;
                if (Sq((x - cx) / S(Clamp(1.34 * _bone, 1.05, 1.85))) + Sq((y - cy) / S(1.48)) <= 1) return Tissue.Bone;
                bool face = x >= cx + S(1.35) && Abs(y - (cy + S(.3))) <= S(.45);
                bool ear = Abs(x - (cx - S(.3))) <= S(.35) && Abs(y - (cy + S(.2))) <= S(.45);
                if (face || ear) return Tissue.Cartilage;
                return Sq((x - cx) / S(1.66)) + Sq((y - cy) / S(1.8)) <= 1 ? Tissue.Flesh : (byte)0;
            });
        }

        void Torso()
        {
            double cx = _cx, yTop = _py - S(3.25), yBot = _py + S(2.85);
            double fatBand = S(0.08 + _fat * 1.42);
            double half = Clamp(S(1.62 * _muscle + 0.42 + _boneExtra) + fatBand + S(0.45), S(1.65), S(5.2));
            double[] tunic = Tint(_b.Tunic, false);
            double[] shadow = Tint(_b.Tunic, true);

            double Belly(double t) => _fat > 0.25 ? Sin(t * Pi) * S(_fat * 0.92) : 0;
            double HalfWidth(double t) => Min(S(5.5), half * (1 - t * .15) + Belly(t) + (1 - t) * S(Max(0, _muscle - 1.0) * 0.55));

            for (int y = Floor(yTop); y <= Floor(yBot); y++)
            {
                double w = HalfWidth((y - yTop) / Max(1, yBot - yTop));
                for (int x = Ceil(cx - w); x <= Floor(cx + w); x++) Dot(x, y, Tissue.Cloth, x < cx - w * .3 ? shadow : tunic);
            }
            Rect(cx - half * .8, yBot - S(1.0), cx + half * .8, yBot - S(.2), Tissue.Cloth, Tint(_b.Trim, false));
            Rect(cx - half * .9, yTop + S(.2), cx + half * .9, yTop + S(1.0), Tissue.Cloth, Tint(_b.Cloak, false));

            Inside((x, y) => {
                double t = (y - yTop) / Max(1, yBot - yTop);
                double w = HalfWidth(t);
                double dx = x - cx;
                double adx = Abs(dx);
                if (Sq((dx - S(.38)) / S(.72)) + Sq((y - (_py - S(.95))) / S(.84)) <= 1) return Tissue.Heart;
                if (Sq((dx + S(.72)) / S(.64 * _lung)) + Sq((y - (_py - S(1.15))) / S(1.05 * _lung)) <= 1) return Tissue.Lung;
                if (Sq((dx - S(1.05)) / S(.58 * _lung)) + Sq((y - (_py - S(1.25))) / S(.95 * _lung)) <= 1) return Tissue.Lung;
                if (adx <= S(.44 * _bone) && y >= yTop + S(.08) && y <= yBot - S(.04)) return Tissue.Spine;
                if (y <= yTop + S(1.0) && adx >= S(1.05) && adx <= S(1.85)) return Tissue.Cartilage;    // khớp vai
                if (y >= yBot - S(.95) && adx >= S(.55) && adx <= S(1.45)) return Tissue.Cartilage;    // khớp hông
                bool rib = y >= yTop + S(.55) && y <= yTop + S(2.95) && adx <= S(1.45 * _bone);
                if (rib && (y - Floor(yTop)) % Math.Max(2, _p.Dens) == 0) return dx > S(1.0 * _bone) ? Tissue.Cartilage : Tissue.Bone;
                if (y >= yBot - S(.95) && y <= yBot - S(.25) && adx <= S(1.2 * _bone)) return Tissue.Bone;    // xương chậu
                if (adx > w - S(.34)) return 0;
                if (adx > w - S(.68)) return Tissue.Skin;
                double localFat = fatBand + Belly(t) * 0.85;
                return _fat > 0.04 && adx > w - S(.68) - localFat && y > yTop + S(.55) ? Tissue.Fat : Tissue.Flesh;
            });
        }

        void Cape()
        {
            double[] cloth = Tint(_b.Cloak, false);
            double[] dark = Tint(_b.Cloak, true);
            double[] trim = Tint(_b.Trim, false);
            double ax = _cx, ay = _py - S(.3), len = S(8.6);
            for (int dy = 0; dy < len; dy++)
            {
                double t = dy / len;
                double x0 = ax - S(1.1) - t * S(3.0);
                double x1 = ax + S(.75) - t * S(.45);
                for (int x = Ceil(x0); x <= Floor(x1); x++)
                {
                    bool edge = dy > len - S(1.0) || x <= Ceil(x0) + 1;
                    Dot(x, ay + dy, Tissue.Cloth, edge ? trim : t > .55 ? dark : cloth);
                }
            }
        }

        // ------------------------------------------------------------------------------------------------ tay
        void UpperArm()
        {
            double len = S(2.95), fat = _fat * 0.52;
            double HalfWidth(double t)
            {
                double bicep = Sin(t * Pi) * Max(0, _muscle - 0.85) * 0.25;
                return Clamp(S((0.88 * _muscle + 0.16 + _boneExtra + fat + bicep) * (1 - t * .12)), S(0.65), S(2.7));
            }

            for (int dy = -Floor(S(.55)); dy <= Floor(len); dy++)
            {
                double w = HalfWidth(Clamp(dy / len, 0, 1));
                for (int x = Ceil(_cx - w); x <= Floor(_cx + w); x++) Dot(x, _py + dy, Tissue.Cloth, dy < S(.95) ? _cloak : _tunic);
            }
            Inside((x, y) => {
                double dy = y - _py;
                double adx = Abs(x - _cx);
                double w = HalfWidth(Clamp(dy / len, 0, 1));
                if (adx <= S(Max(.50, .42 * _bone)) && (dy <= S(.3) || dy >= len - S(.45))) return Tissue.Cartilage;
                if (adx <= S(.34 * _bone)) return Tissue.Bone;
                if (x > _cx + S(.34 * _bone) && x <= _cx + S(.34 * _bone + .38 * _muscle)) return Tissue.Tendon;
                if (adx > w - S(.26)) return 0;
                if (adx > w - S(.50)) return Tissue.Skin;
                return _fat > 0.12 && adx > w - S(.50) - S(fat * 0.90) ? Tissue.Fat : Tissue.Flesh;
            });
        }

        void Forearm()
        {
            double len = S(2.65), fat = _fat * 0.34;
            double HalfWidth(double t) => Clamp(S((0.76 * _muscle + 0.14 + _boneExtra + fat) * (1 - t * .16)), S(0.55), S(2.4));

            for (int dy = -Floor(S(.48)); dy <= Floor(len); dy++)
            {
                double t = Clamp(dy / len, 0, 1), w = HalfWidth(t);
                bool cuff = t < .32, band = t >= .68 && t <= .85;
                for (int x = Ceil(_cx - w); x <= Floor(_cx + w); x++)
                    Dot(x, _py + dy, cuff || band ? Tissue.Cloth : Tissue.Skin, band ? _trim : cuff ? _tunic : _skin);
            }
            Inside((x, y) => {
                double dy = y - _py;
                double t = Clamp(dy / len, 0, 1);
                double adx = Abs(x - _cx);
                double w = HalfWidth(t);
                if (adx <= S(Max(.44, .38 * _bone)) && (dy <= S(.22) || dy >= len - S(.4))) return Tissue.Cartilage;
                if (adx <= S(.30 * _bone)) return Tissue.Bone;
                if (x > _cx + S(.30 * _bone) && x <= _cx + S(.30 * _bone + .36 * _muscle)) return Tissue.Tendon;
                if (adx > w - S(.26)) return 0;
                if ((t < .32 || t >= .68 && t <= .85) && adx > w - S(.48)) return Tissue.Skin;
                return _fat > 0.20 && adx > w - S(.48) - S(fat * 0.88) ? Tissue.Fat : Tissue.Flesh;
            });
        }

        void Hand()
        {
            double len = S(1.45);
            Ellipse(_cx + S(.1), _py + S(.55), S(.82 * (0.85 + 0.15 * _bone)), S(.92), Tissue.Skin, _skin);
            Inside((x, y) => {
                double dy = y - _py, adx = Abs(x - _cx);
                if (dy <= S(.18) && adx <= S(.45)) return Tissue.Cartilage;
                if (adx <= S(.28 * _bone) && dy <= len * .78) return Tissue.Bone;
                return x > _cx + S(.25) && dy <= len * .7 ? Tissue.Tendon : (byte)0;
            });
        }

        // ------------------------------------------------------------------------------------------------ chân
        void Thigh()
        {
            double len = S(3.55), fat = _fat * 0.65;
            double HalfWidth(double t) => Clamp(S((0.94 * _muscle + 0.18 + _boneExtra + fat) * (1 - t * .14)), S(0.70), S(3.0));

            for (int dy = -Floor(S(.5)); dy <= Floor(len); dy++)
            {
                double w = HalfWidth(Clamp(dy / len, 0, 1));
                for (int x = Ceil(_cx - w); x <= Floor(_cx + w); x++) Dot(x, _py + dy, Tissue.Cloth, _tunic);
            }
            Inside((x, y) => {
                double dy = y - _py;
                double adx = Abs(x - _cx);
                double w = HalfWidth(Clamp(dy / len, 0, 1));
                if (adx <= S(Max(.54, .46 * _bone)) && (dy <= S(.3) || dy >= len - S(.48))) return Tissue.Cartilage;
                if (adx <= S(.38 * _bone)) return Tissue.Bone;
                if (x < _cx - S(.38 * _bone) && x >= _cx - S(.38 * _bone + .42 * _muscle)) return Tissue.Tendon;
                if (adx > w - S(.26)) return 0;
                if (adx > w - S(.52)) return Tissue.Skin;
                return _fat > 0.10 && adx > w - S(.52) - S(fat * 0.90) ? Tissue.Fat : Tissue.Flesh;
            });
        }

        void Shin()
        {
            double len = S(3.3), fat = _fat * 0.36;
            double HalfWidth(double t)
            {
                double calf = Sin(t * Pi) * Max(0, _muscle - 0.85) * 0.22;
                return Clamp(S((0.80 * _muscle + 0.16 + _boneExtra + fat + calf) * (1 - t * .15)), S(0.60), S(2.6));
            }

            for (int dy = -Floor(S(.48)); dy <= Floor(len); dy++)
            {
                double t = Clamp(dy / len, 0, 1), w = HalfWidth(t);
                bool boot = t > .25, strap = t >= .22 && t <= .38;
                for (int x = Ceil(_cx - w); x <= Floor(_cx + w); x++)
                    Dot(x, _py + dy, boot ? Tissue.Skin : Tissue.Cloth, strap ? _trim : boot ? _boot : _tunic);
            }
            Inside((x, y) => {
                double dy = y - _py;
                double t = Clamp(dy / len, 0, 1);
                double adx = Abs(x - _cx);
                double w = HalfWidth(t);
                if (adx <= S(Max(.52, .44 * _bone)) && (dy <= S(.25) || dy >= len - S(.42))) return Tissue.Cartilage;
                if (adx <= S(.34 * _bone)) return Tissue.Bone;
                if (x < _cx - S(.34 * _bone) && x >= _cx - S(.34 * _bone + .38 * _muscle)) return Tissue.Tendon;
                if (adx > w - S(.26)) return 0;
                if (t <= .25 && adx > w - S(.50)) return Tissue.Skin;
                return _fat > 0.20 && adx > w - S(.50) - S(fat * 0.88) ? Tissue.Fat : Tissue.Flesh;
            });
        }

        void Foot()
        {
            Rect(_cx - S(.82), _py - S(.38), _cx + S(1.85), _py + S(1.1), Tissue.Skin, _boot);
            Rect(_cx - S(.65), _py - S(.42), _cx + S(.65), _py - S(.08), Tissue.Cloth, _trim);
            Inside((x, y) => {
                double dy = y - _py;
                if (dy <= S(.12) && Abs(x - _cx) <= S(Max(.54, .46 * _bone))) return Tissue.Cartilage;
                if (dy >= S(.05) && dy <= S(.75) && x >= _cx - S(.48) && x <= _cx + S(1.35)) return Tissue.Bone;
                return dy < S(.2) && x >= _cx - S(.65) && x < _cx - S(.15) ? Tissue.Tendon : (byte)0;
            });
        }
    }
}
