using System;
using System.Collections.Generic;
using Battle.Model;
using Battle.View;
using Battle.Weapons;

namespace Battle.WeaponView
{
    /// <summary>
    /// Tô vũ khí từng ô vi: màu chất của thế giới, lưỡi và mũi sáng hơn, cán tối hơn, chỗ mòn xỉn đi. Ảnh của mỗi vũ khí được giữ lại, chỉ
    /// tô lại khi nó mòn hay mẻ.
    /// </summary>
    public sealed class WeaponPainter
    {
        sealed class Picture
        {
            public uint[] Image;
            public int Version = -1;
        }

        const int MostPictures = 200;
        readonly MaterialDef[] _mats;
        readonly int[] _tint = new int[Enum.GetValues(typeof(Role)).Length];
        readonly Dictionary<Weapon, Picture> _pictures = new Dictionary<Weapon, Picture>();

        public WeaponPainter(WeaponCatalog catalog)
        {
            _mats = catalog.Model.Materials.Defs;
            _tint[(int)Role.Edge] = 46;
            _tint[(int)Role.Tip] = 52;
            _tint[(int)Role.Hook] = 40;
            _tint[(int)Role.Face] = 34;
            _tint[(int)Role.Blade] = 18;
            _tint[(int)Role.Guard] = 14;
            _tint[(int)Role.Pommel] = 10;
            _tint[(int)Role.Socket] = -6;
            _tint[(int)Role.Shaft] = -8;
            _tint[(int)Role.Handle] = -14;
        }

        public void Clear() => _pictures.Clear();

        public void Draw(Canvas c, Weapon w)
        {
            if (w.Dead || w.Live == 0) return;
            if (!_pictures.TryGetValue(w, out Picture p))
            {
                if (_pictures.Count >= MostPictures) _pictures.Clear();
                _pictures.Add(w, p = new Picture { Image = new uint[w.Mat.Length] });
            }
            if (p.Version != w.Version)
            {
                p.Version = w.Version;
                Paint(w, p.Image);
            }
            // quay mặt sang trái thì vũ khí lật trên–dưới quanh cán: bằng xoay nửa vòng rồi lật ngang
            double turn = w.Flip < 0 ? w.Ang + Math.PI : w.Ang;
            c.Sprite(p.Image, w.W, w.H, w.Plan.Front.Lx, w.Plan.Front.Ly, w.X, w.Y, turn, w.Flip, 1.0 / w.Dens);
        }

        /// <summary>Tô cả lưới ô vi W × H của vũ khí, hàng trên trước; ô trống bằng 0.</summary>
        public void Paint(Weapon w, uint[] image)
        {
            for (int i = 0; i < w.Mat.Length; i++) image[i] = w.Mat[i] == 0 ? 0 : ColorOf(w, i);
        }

        uint ColorOf(Weapon w, int i)
        {
            int rgb = _mats[w.Mat[i]].Color;
            int add = _tint[w.Parts[i]] + (i % w.W * 7 + i / w.W * 13) % 5 - 2;
            double worn = 1 - .35 * (1 - Math.Max(0, Math.Min(1, w.Hp[i])));
            int Channel(int shift) => Math.Max(0, Math.Min(255, (int)(((rgb >> shift & 255) + add) * worn)));
            return Canvas.Solid(Channel(16) << 16 | Channel(8) << 8 | Channel(0));
        }
    }
}
