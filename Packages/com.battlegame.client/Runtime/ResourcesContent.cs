using Battle.Model;
using UnityEngine;

namespace Battle.Client
{
    /// <summary>Đọc JSON nội dung từ các thư mục Resources/Battle của package com.battlegame.model và com.battlegame.boss.</summary>
    sealed class ResourcesContent : IContentSource
    {
        public string Read(string name)
        {
            var asset = Resources.Load<TextAsset>("Battle/" + name);
            if (asset == null)
                throw new System.IO.FileNotFoundException("Không tìm thấy Resources/Battle/" + name + ".json — package com.battlegame."
                    + (name.StartsWith("Bosses/") ? "boss" : "model") + " còn đủ file không?");
            return asset.text;
        }
    }

    /// <summary>Hai phông của HUD (giấy phép OFL, nằm trong Resources/Battle/Fonts). Thiếu phông thì dùng phông sẵn có của Unity.</summary>
    sealed class Fonts
    {
        public readonly Font Title, Body, Strong;

        public Fonts()
        {
            Title = Load("BarlowCondensed-Bold");
            Body = Load("BeVietnamPro-Medium");
            Strong = Load("BeVietnamPro-SemiBold");
        }

        static Font Load(string name)
        {
            var font = Resources.Load<Font>("Battle/Fonts/" + name);
            return font != null ? font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        public Font Of(View.HudFont f) => f == View.HudFont.Title ? Title : f == View.HudFont.Strong ? Strong : Body;
    }
}
