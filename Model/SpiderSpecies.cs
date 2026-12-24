using System;
using System.Collections.Generic;
using System.Windows.Media;

namespace DesktopSpider.Model
{
    public enum MarkingStyle
    {
        CrossFolium,     // Garden orb-weaver diamond/cross
        JumpingStripes,  // Fuzzy white bands + teal chelicerae
        RedHourglass,    // Black widow crimson hourglass
        GoldenBanded,    // Golden silk elongated spotted bands
        WolfStripes,     // Bold longitudinal racing stripes
        PeacockFan,      // Iridescent blue/orange/gold fan
        GhostDelicate,   // Pearlescent subtle markings
        TarantulaFuzzy,  // Velvety dark + fiery orange knees
        SpinyShell,      // Spiny-backed orb-weaver with 6 shell spikes + spots
        GreenLynxChevron,// Emerald leaf-green with coral chevrons
        WaspZebra,       // Bold yellow & black tiger/wasp stripes
        GoliathRust,     // Giant velvety mahogany with bronze tips
        CobaltSapphire,  // Metallic electric-blue legs + copper abdomen
        MarbledPumpkin   // Vivid pumpkin-orange with dark marbled pattern
    }

    public sealed class SpiderSpecies
    {
        public string Id;
        public string Name;
        public string Subtitle;
        public Color BodyColor;
        public Color CephColor;        // optional distinct cephalothorax color (alpha=0 => use BodyColor)
        public Color LegColor;
        public Color AccentColor;
        public Color AccentSecondary;
        public MarkingStyle Marking;
        public double SizeScale = 1.0;
        public double LegLengthScale = 1.0;
        public double LegThickness = 1.0;
        public double AbdomenLen = 8.6;
        public double AbdomenWid = 6.6;
        public double CephLen = 5.2;
        public double CephWid = 4.4;
        public bool BigFrontEyes;
        public bool BandedLegs;
        public bool RedKnees;
        public bool GlossyBody;
        public bool Translucent;
        public bool CanCasualHop;
        public double SpeedMult = 1.0;

        public Color EffectiveCephColor => CephColor.A > 0 ? CephColor : BodyColor;

        public static readonly IReadOnlyList<SpiderSpecies> All = new List<SpiderSpecies>
        {
            new SpiderSpecies
            {
                Id = "GardenOrbWeaver",
                Name = "Bahçe Örümceği (Orb-Weaver)",
                Subtitle = "Sıcak kahverengi, sırtı desenli klasik ağ ustası",
                BodyColor = Color.FromRgb(108, 74, 52),
                LegColor = Color.FromRgb(94, 64, 46),
                AccentColor = Color.FromRgb(236, 178, 96),
                AccentSecondary = Color.FromRgb(42, 28, 20),
                Marking = MarkingStyle.CrossFolium,
                SizeScale = 1.0, LegLengthScale = 1.0, LegThickness = 1.0,
                AbdomenLen = 8.8, AbdomenWid = 6.8, CephLen = 5.0, CephWid = 4.3,
                SpeedMult = 1.0
            },
            new SpiderSpecies
            {
                Id = "JumpingSpider",
                Name = "Zıplayan Örümcek (Jumping)",
                Subtitle = "İri meraklı gözlü, zümrüt ağızlı, enerjik ve sevimli",
                BodyColor = Color.FromRgb(44, 42, 48),
                LegColor = Color.FromRgb(58, 55, 62),
                AccentColor = Color.FromRgb(236, 238, 244),
                AccentSecondary = Color.FromRgb(42, 214, 172),
                Marking = MarkingStyle.JumpingStripes,
                SizeScale = 0.96, LegLengthScale = 0.78, LegThickness = 1.25,
                AbdomenLen = 7.4, AbdomenWid = 6.0, CephLen = 5.6, CephWid = 5.2,
                BigFrontEyes = true, BandedLegs = true, CanCasualHop = true,
                SpeedMult = 1.12
            },
            new SpiderSpecies
            {
                Id = "BlackWidow",
                Name = "Karadul (Black Widow)",
                Subtitle = "Parlak siyah, kızıl kum saati desenli, uzun zarif bacaklı",
                BodyColor = Color.FromRgb(28, 28, 34),
                LegColor = Color.FromRgb(34, 34, 42),
                AccentColor = Color.FromRgb(235, 36, 44),
                AccentSecondary = Color.FromRgb(110, 115, 130),
                Marking = MarkingStyle.RedHourglass,
                SizeScale = 1.02, LegLengthScale = 1.18, LegThickness = 0.86,
                AbdomenLen = 9.0, AbdomenWid = 7.6, CephLen = 4.5, CephWid = 3.9,
                GlossyBody = true,
                SpeedMult = 1.05
            },
            new SpiderSpecies
            {
                Id = "GoldenSilk",
                Name = "Altın İpek Örümceği (Golden Orb)",
                Subtitle = "Uzun altın-siyah halkalı bacaklar, ince zarif gövde",
                BodyColor = Color.FromRgb(176, 138, 42),
                LegColor = Color.FromRgb(64, 54, 36),
                AccentColor = Color.FromRgb(248, 218, 92),
                AccentSecondary = Color.FromRgb(48, 44, 32),
                Marking = MarkingStyle.GoldenBanded,
                SizeScale = 1.04, LegLengthScale = 1.26, LegThickness = 0.84,
                AbdomenLen = 10.6, AbdomenWid = 5.4, CephLen = 5.0, CephWid = 4.0,
                BandedLegs = true,
                SpeedMult = 1.04
            },
            new SpiderSpecies
            {
                Id = "WolfSpider",
                Name = "Kurt Örümceği (Wolf)",
                Subtitle = "Çizgili, güçlü bacaklı, hızlı koşan avcı",
                BodyColor = Color.FromRgb(118, 102, 86),
                LegColor = Color.FromRgb(102, 88, 74),
                AccentColor = Color.FromRgb(208, 192, 168),
                AccentSecondary = Color.FromRgb(46, 38, 32),
                Marking = MarkingStyle.WolfStripes,
                SizeScale = 1.10, LegLengthScale = 1.06, LegThickness = 1.22,
                AbdomenLen = 8.8, AbdomenWid = 6.2, CephLen = 6.0, CephWid = 5.0,
                SpeedMult = 1.22
            },
            new SpiderSpecies
            {
                Id = "PeacockSpider",
                Name = "Tavus Kuşu Örümceği (Peacock)",
                Subtitle = "Yanardöner mavi, kızıl ve altın desenli minik dansçı",
                BodyColor = Color.FromRgb(46, 52, 68),
                LegColor = Color.FromRgb(138, 108, 78),
                AccentColor = Color.FromRgb(44, 178, 245),
                AccentSecondary = Color.FromRgb(246, 92, 48),
                Marking = MarkingStyle.PeacockFan,
                SizeScale = 0.90, LegLengthScale = 0.82, LegThickness = 1.10,
                AbdomenLen = 7.6, AbdomenWid = 6.6, CephLen = 5.3, CephWid = 4.9,
                BigFrontEyes = true, BandedLegs = true, CanCasualHop = true,
                SpeedMult = 1.10
            },
            new SpiderSpecies
            {
                Id = "GhostSpider",
                Name = "Hayalet Örümcek (Snow / Ghost)",
                Subtitle = "Yarı saydam sedefli beyaz ve buz mavisi tonlarda zarif tür",
                BodyColor = Color.FromRgb(212, 222, 232),
                LegColor = Color.FromRgb(186, 200, 214),
                AccentColor = Color.FromRgb(140, 198, 242),
                AccentSecondary = Color.FromRgb(248, 252, 255),
                Marking = MarkingStyle.GhostDelicate,
                SizeScale = 0.96, LegLengthScale = 1.10, LegThickness = 0.88,
                AbdomenLen = 8.2, AbdomenWid = 6.0, CephLen = 4.9, CephWid = 4.1,
                Translucent = true,
                SpeedMult = 1.0
            },
            new SpiderSpecies
            {
                Id = "Tarantula",
                Name = "Kırmızı Diz Tarantula (Red-Knee)",
                Subtitle = "Kadifemsi koyu gövde, turuncu-kızıl eklemli güçlü bacaklar",
                BodyColor = Color.FromRgb(56, 44, 40),
                LegColor = Color.FromRgb(48, 38, 34),
                AccentColor = Color.FromRgb(240, 108, 42),
                AccentSecondary = Color.FromRgb(252, 186, 104),
                Marking = MarkingStyle.TarantulaFuzzy,
                SizeScale = 1.18, LegLengthScale = 0.96, LegThickness = 1.55,
                AbdomenLen = 9.4, AbdomenWid = 7.6, CephLen = 6.4, CephWid = 5.6,
                RedKnees = true,
                SpeedMult = 0.86
            },
            new SpiderSpecies
            {
                Id = "SpinyOrbWeaver",
                Name = "Dikenli Kabuk Örümceği (Spiny Orb)",
                Subtitle = "Kızıl dikenli beyaz-sarı kabuğu ve benekleriyle ikonik ağ örümceği",
                BodyColor = Color.FromRgb(245, 240, 222),
                CephColor = Color.FromRgb(44, 40, 44),
                LegColor = Color.FromRgb(48, 44, 48),
                AccentColor = Color.FromRgb(226, 46, 42),
                AccentSecondary = Color.FromRgb(26, 24, 28),
                Marking = MarkingStyle.SpinyShell,
                SizeScale = 1.02, LegLengthScale = 0.86, LegThickness = 0.95,
                AbdomenLen = 7.4, AbdomenWid = 9.0, CephLen = 4.4, CephWid = 4.2,
                GlossyBody = true,
                SpeedMult = 0.96
            },
            new SpiderSpecies
            {
                Id = "GreenLynx",
                Name = "Zümrüt Vaşak Örümceği (Green Lynx)",
                Subtitle = "Canlı yaprak yeşili gövde, mercan çizgili çevik avcı",
                BodyColor = Color.FromRgb(74, 186, 86),
                CephColor = Color.FromRgb(88, 202, 96),
                LegColor = Color.FromRgb(108, 206, 94),
                AccentColor = Color.FromRgb(240, 108, 108),
                AccentSecondary = Color.FromRgb(218, 250, 185),
                Marking = MarkingStyle.GreenLynxChevron,
                SizeScale = 1.02, LegLengthScale = 1.18, LegThickness = 0.88,
                AbdomenLen = 9.6, AbdomenWid = 5.4, CephLen = 5.2, CephWid = 4.3,
                Translucent = true, CanCasualHop = true,
                SpeedMult = 1.15
            },
            new SpiderSpecies
            {
                Id = "WaspSpider",
                Name = "Kaplan / Eşekarısı Örümceği (Wasp)",
                Subtitle = "Sarı-siyah kaplan çizgili, gümüş başlık ve uzun halkalı bacaklar",
                BodyColor = Color.FromRgb(246, 206, 38),
                CephColor = Color.FromRgb(210, 214, 222),
                LegColor = Color.FromRgb(46, 44, 40),
                AccentColor = Color.FromRgb(248, 210, 44),
                AccentSecondary = Color.FromRgb(24, 22, 24),
                Marking = MarkingStyle.WaspZebra,
                SizeScale = 1.06, LegLengthScale = 1.22, LegThickness = 0.90,
                AbdomenLen = 10.4, AbdomenWid = 5.8, CephLen = 4.9, CephWid = 4.3,
                BandedLegs = true,
                SpeedMult = 1.04
            },
            new SpiderSpecies
            {
                Id = "CobaltBlue",
                Name = "Mavi Safir Tarantula (Cobalt / GBB)",
                Subtitle = "Elektrik kobalt mavisi bacaklar ve bakır-turuncu gövdeli egzotik tür",
                BodyColor = Color.FromRgb(214, 102, 38),
                CephColor = Color.FromRgb(32, 118, 216),
                LegColor = Color.FromRgb(36, 106, 224),
                AccentColor = Color.FromRgb(110, 198, 255),
                AccentSecondary = Color.FromRgb(145, 58, 20),
                Marking = MarkingStyle.CobaltSapphire,
                SizeScale = 1.14, LegLengthScale = 1.0, LegThickness = 1.44,
                AbdomenLen = 9.2, AbdomenWid = 7.2, CephLen = 6.0, CephWid = 5.3,
                BandedLegs = true,
                SpeedMult = 0.92
            },
            new SpiderSpecies
            {
                Id = "MarbledPumpkin",
                Name = "Balkabağı Mermer Örümceği (Marbled)",
                Subtitle = "Canlı sonbahar turuncusu, koyu çikolata mermer desenli",
                BodyColor = Color.FromRgb(236, 128, 34),
                CephColor = Color.FromRgb(186, 114, 54),
                LegColor = Color.FromRgb(178, 102, 42),
                AccentColor = Color.FromRgb(46, 30, 22),
                AccentSecondary = Color.FromRgb(255, 206, 112),
                Marking = MarkingStyle.MarbledPumpkin,
                SizeScale = 1.05, LegLengthScale = 1.02, LegThickness = 1.04,
                AbdomenLen = 9.2, AbdomenWid = 8.2, CephLen = 4.8, CephWid = 4.3,
                BandedLegs = true, GlossyBody = true,
                SpeedMult = 0.98
            },
            new SpiderSpecies
            {
                Id = "GoliathBirdeater",
                Name = "Goliath Dev Tarantula (Birdeater)",
                Subtitle = "Kızıl-maun kadifemsi dev gövde, kalın güçlü bacaklar, sakin karakter",
                BodyColor = Color.FromRgb(112, 54, 34),
                CephColor = Color.FromRgb(126, 62, 38),
                LegColor = Color.FromRgb(102, 48, 30),
                AccentColor = Color.FromRgb(218, 152, 92),
                AccentSecondary = Color.FromRgb(64, 28, 18),
                Marking = MarkingStyle.GoliathRust,
                SizeScale = 1.28, LegLengthScale = 0.98, LegThickness = 1.68,
                AbdomenLen = 9.8, AbdomenWid = 7.9, CephLen = 6.8, CephWid = 6.0,
                SpeedMult = 0.80
            }
        };

        public static SpiderSpecies ById(string id)
        {
            if (!string.IsNullOrEmpty(id))
                foreach (var s in All) if (s.Id == id) return s;
            return All[0];
        }

        public static SpiderSpecies PickRandom(Random rng) => All[rng.Next(All.Count)];
    }
}
