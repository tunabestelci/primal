using UnityEngine;

namespace Primal.Art
{
    /// <summary>
    /// Oyunun ortak renk paleti. Tum prosedurel modeller renklerini buradan alir,
    /// boylece her sey ayni oyundan cikmis gibi gorunur.
    /// </summary>
    public static class PrimalPalette
    {
        // Cimen / zemin
        public static readonly Color GrassA = Hex("68A83F");
        public static readonly Color GrassB = Hex("5A9A3A");
        public static readonly Color GrassC = Hex("7AB84A");
        public static readonly Color GrassDry = Hex("9DB352");
        public static readonly Color GrassTip = Hex("A6CF5E");
        public static readonly Color Dirt = Hex("A07A55");
        public static readonly Color DirtDark = Hex("82603F");

        // Kaya
        public static readonly Color RockA = Hex("9B9A96");
        public static readonly Color RockB = Hex("8A8C8E");
        public static readonly Color RockWarm = Hex("A59A8C");
        public static readonly Color Moss = Hex("7FA34A");

        // Agac
        public static readonly Color Bark = Hex("7A5236");
        public static readonly Color BarkDark = Hex("5F3F2A");
        public static readonly Color PineA = Hex("3F7F4A");
        public static readonly Color PineB = Hex("4A8C50");
        public static readonly Color PineC = Hex("366F43");
        public static readonly Color LeafA = Hex("6FAE45");
        public static readonly Color LeafB = Hex("82BD4E");
        public static readonly Color LeafC = Hex("5E9C3E");

        // Cicekler
        public static readonly Color FlowerPink = Hex("E86FB0");
        public static readonly Color FlowerYellow = Hex("F4D35E");
        public static readonly Color FlowerWhite = Hex("F3EFE6");
        public static readonly Color FlowerPurple = Hex("A77BE0");

        // Uzak daglar
        public static readonly Color MountainA = Hex("6F8FA0");
        public static readonly Color MountainB = Hex("7C9AAA");

        // Kamp
        public static readonly Color Ember = Hex("FF7A2E");

        public static Color Hex(string hex)
        {
            ColorUtility.TryParseHtmlString("#" + hex, out var c);
            return c;
        }

        /// <summary>Rengi biraz aciklastir/koyulastir (yuzey basina tatli bir ceşitlilik icin).</summary>
        public static Color Vary(Color c, float amount, System.Random rng)
        {
            float f = 1f + ((float)rng.NextDouble() * 2f - 1f) * amount;
            return new Color(c.r * f, c.g * f, c.b * f, c.a);
        }
    }
}
