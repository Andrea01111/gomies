// Contenu STATIQUE de la méta-progression : portage de prototype/js/meta/catalog.js.
// Aucune logique ici : données pures, réutilisables côté serveur.
// Inspiration : Clash Royale (cartes améliorables, coffres à minuteur,
// trophées/ligues) + Clash of Clans (niveau de compte).
using System.Collections.Generic;

namespace Gomies.Meta
{
    public enum Rarity { Common, Rare, Epic }

    public enum Currency { Gold, Gems }

    public enum SkinKind { Color, Accessory }

    public sealed class RarityDef
    {
        public string Name; public string Color; public int MaxLevel;
    }

    public sealed class CardDef
    {
        public string Id; public int Slot; public string Name; public string Icon; public Rarity Rarity;
        public string Desc; public string Stat; public float Base; public string Unit;
        /// <summary>Paramètres de sorts multipliés par le bonus de niveau.</summary>
        public string[] Boost;
    }

    public sealed class LeagueDef
    {
        public string Id; public string Name; public int Min; public int AiLevel; public string Color; public string Icon;
    }

    public sealed class ChestDef
    {
        public string Id; public string Name; public string Icon; public float Hours;
        public int GoldMin, GoldMax; public int Cards; public float RareP, EpicP; public int GemsMin, GemsMax; public string Color;
    }

    public sealed class SkinDef
    {
        public string Id; public SkinKind Kind; public string Name;
        /// <summary>Couleur 0xRRGGBB (Kind = Color).</summary>
        public int Hex;
        /// <summary>Nom du GLB d'accessoire (Kind = Accessory), null = aucun.</summary>
        public string Asset;
        public int Price; public Currency Currency;
        /// <summary>Non null = déblocage spécial (pas achetable).</summary>
        public string Unlock;
    }

    public sealed class ShopChestOffer { public string Id; public string Chest; public int Price; public Currency Currency; }
    public sealed class ShopGoldOffer { public string Id; public int Qty; public int Price; public Currency Currency; public string Icon; }
    public sealed class ShopGemsOffer { public string Id; public int Qty; public string Label; public string Icon; }

    public static class Catalog
    {
        /// <summary>Démo / test fermé : 1 h réelle = 1 min. Mettre 1 pour des durées « vraies ».</summary>
        public const double DemoTimeScale = 1.0 / 60.0;

        public static readonly Dictionary<Rarity, RarityDef> Rarities = new Dictionary<Rarity, RarityDef>
        {
            { Rarity.Common, new RarityDef { Name = "Commune", Color = "#8FD0F5", MaxLevel = 10 } },
            { Rarity.Rare,   new RarityDef { Name = "Rare",    Color = "#FFA94D", MaxLevel = 10 } },
            { Rarity.Epic,   new RarityDef { Name = "Épique",  Color = "#B491FF", MaxLevel = 10 } },
        };

        /// <summary>Cartes de sorts ; Slot = index du sort dans le HUD.</summary>
        public static readonly CardDef[] Cards =
        {
            new CardDef { Id = "shield", Slot = 0, Name = "Bouclier", Icon = "🛡️", Rarity = Rarity.Common,
                Desc = "Bulle protectrice pendant la chute.", Stat = "Durée", Base = 3.5f, Unit = "s", Boost = new[] { "shieldDuration" } },
            new CardDef { Id = "turbo", Slot = 1, Name = "Turbo", Icon = "⚡", Rarity = Rarity.Common,
                Desc = "Accélère ta chute et ton pilotage.", Stat = "Durée", Base = 3.0f, Unit = "s", Boost = new[] { "turboDuration" } },
            new CardDef { Id = "magnet", Slot = 2, Name = "Aimant", Icon = "🧲", Rarity = Rarity.Rare,
                Desc = "Attire tes Gomies jumeaux pour fusionner.", Stat = "Durée", Base = 3.0f, Unit = "s", Boost = new[] { "magnetDuration" } },
            new CardDef { Id = "wave", Slot = 3, Name = "Onde", Icon = "💥", Rarity = Rarity.Epic,
                Desc = "Onde de choc qui repousse et blesse l'adversaire.", Stat = "Dégâts", Base = 12f, Unit = "", Boost = new[] { "ondeDmg", "ondePush" } },
        };

        /// <summary>Bonus par niveau au-dessus de 1 (choix d'Andrea : modèle Clash Royale).</summary>
        public const float LevelBonus = 0.06f;

        // index = niveau actuel (1..9) → coût pour passer au suivant
        public static readonly int[] UpgradeCards = { 0, 2, 4, 10, 20, 50, 100, 200, 400, 800 };
        public static readonly int[] UpgradeGold = { 0, 5, 20, 50, 150, 400, 1000, 2000, 4000, 8000 };
        public static readonly int[] UpgradeXp = { 0, 4, 5, 6, 10, 25, 50, 100, 200, 400 };

        public static readonly Dictionary<Rarity, double> RarityCardMult = new Dictionary<Rarity, double>
        {
            { Rarity.Common, 1.0 }, { Rarity.Rare, 0.4 }, { Rarity.Epic, 0.1 },
        };

        public static int XpForLevel(int lv) => 20 + lv * 25 + lv * lv * 5;
        public const int MaxAccountLevel = 30;
        public static (int gold, int gems) LevelUpReward(int lv) => (50 * lv, 10);

        public static readonly LeagueDef[] Leagues =
        {
            new LeagueDef { Id = "prairie", Name = "Prairie Bonbon",   Min = 0,    AiLevel = 1, Color = "#7BE495", Icon = "🍬" },
            new LeagueDef { Id = "lagon",   Name = "Lagon Corail",     Min = 200,  AiLevel = 2, Color = "#2FD3FF", Icon = "🪸" },
            new LeagueDef { Id = "chateau", Name = "Château Gélatine", Min = 500,  AiLevel = 3, Color = "#FF6FB5", Icon = "🏰" },
            new LeagueDef { Id = "ciel",    Name = "Ciel Sucré",       Min = 1000, AiLevel = 5, Color = "#B491FF", Icon = "🎈" },
            new LeagueDef { Id = "olympe",  Name = "Olympe Gomie",     Min = 1800, AiLevel = 7, Color = "#FFC93C", Icon = "👑" },
        };

        public const int TrophiesWin = 30;
        public const int TrophiesLose = -18;

        public static readonly Dictionary<string, ChestDef> Chests = new Dictionary<string, ChestDef>
        {
            { "free",   new ChestDef { Id = "free",   Name = "Coffre gratuit",  Icon = "🎁", Hours = 0f,   GoldMin = 15,  GoldMax = 30,  Cards = 4,  RareP = 0.15f, EpicP = 0.02f, GemsMin = 0, GemsMax = 0,  Color = "#59E38B" } },
            { "wood",   new ChestDef { Id = "wood",   Name = "Coffre en bois",  Icon = "📦", Hours = 0.5f, GoldMin = 20,  GoldMax = 40,  Cards = 5,  RareP = 0.15f, EpicP = 0.02f, GemsMin = 0, GemsMax = 0,  Color = "#C98A4B" } },
            { "silver", new ChestDef { Id = "silver", Name = "Coffre d'argent", Icon = "🥈", Hours = 3f,   GoldMin = 40,  GoldMax = 70,  Cards = 12, RareP = 0.20f, EpicP = 0.04f, GemsMin = 0, GemsMax = 2,  Color = "#C9D6E8" } },
            { "gold",   new ChestDef { Id = "gold",   Name = "Coffre d'or",     Icon = "🥇", Hours = 8f,   GoldMin = 120, GoldMax = 200, Cards = 35, RareP = 0.25f, EpicP = 0.08f, GemsMin = 2, GemsMax = 6,  Color = "#FFC93C" } },
            { "magic",  new ChestDef { Id = "magic",  Name = "Coffre magique",  Icon = "🔮", Hours = 12f,  GoldMin = 300, GoldMax = 450, Cards = 80, RareP = 0.35f, EpicP = 0.15f, GemsMin = 5, GemsMax = 12, Color = "#B491FF" } },
        };

        /// <summary>Cycle déterministe des coffres de victoire (comme Clash Royale).</summary>
        public static readonly string[] ChestCycle = { "silver", "silver", "wood", "gold", "silver", "silver", "gold", "silver", "magic" };
        public const int ChestSlots = 4;
        public const float FreeChestHours = 4f;
        public const int GemsPer10Min = 1;

        public static readonly SkinDef[] Skins =
        {
            new SkinDef { Id = "c-gelee",     Kind = SkinKind.Color, Name = "Gelée turquoise", Hex = 0x2596A4, Price = 0,   Currency = Currency.Gold },
            new SkinDef { Id = "c-bleu",      Kind = SkinKind.Color, Name = "Bleu bonbon",     Hex = 0x2FA8FF, Price = 0,   Currency = Currency.Gold },
            new SkinDef { Id = "c-rose",      Kind = SkinKind.Color, Name = "Rose fraise",     Hex = 0xFF5FA8, Price = 0,   Currency = Currency.Gold },
            new SkinDef { Id = "c-jaune",     Kind = SkinKind.Color, Name = "Jaune citron",    Hex = 0xFFD400, Price = 300, Currency = Currency.Gold },
            new SkinDef { Id = "c-violet",    Kind = SkinKind.Color, Name = "Violet raisin",   Hex = 0x9B5BFF, Price = 300, Currency = Currency.Gold },
            new SkinDef { Id = "c-turquoise", Kind = SkinKind.Color, Name = "Turquoise lagon", Hex = 0x21E0CE, Price = 60,  Currency = Currency.Gems },
            new SkinDef { Id = "c-orange",    Kind = SkinKind.Color, Name = "Orange sanguine", Hex = 0xFF8A1F, Price = 60,  Currency = Currency.Gems },
            new SkinDef { Id = "a-none",      Kind = SkinKind.Accessory, Name = "Sans accessoire", Asset = null,      Price = 0,   Currency = Currency.Gold },
            new SkinDef { Id = "a-antenna",   Kind = SkinKind.Accessory, Name = "Antenne",         Asset = "antenna", Price = 500, Currency = Currency.Gold },
            new SkinDef { Id = "a-hat",       Kind = SkinKind.Accessory, Name = "Chapeau",         Asset = "hat",     Price = 120, Currency = Currency.Gems },
            new SkinDef { Id = "a-glasses",   Kind = SkinKind.Accessory, Name = "Lunettes",        Asset = "glasses", Price = 150, Currency = Currency.Gems },
            new SkinDef { Id = "a-crown",     Kind = SkinKind.Accessory, Name = "Couronne",        Asset = "crown",   Price = 0,   Currency = Currency.Gold, Unlock = "Ligue Olympe Gomie" },
            new SkinDef { Id = "a-halo",      Kind = SkinKind.Accessory, Name = "Auréole",         Asset = "halo",    Price = 400, Currency = Currency.Gems },
        };

        // Boutique FICTIVE : aucun paiement réel.
        public static readonly Dictionary<Rarity, int> DailyCardPrice = new Dictionary<Rarity, int>
        {
            { Rarity.Common, 10 }, { Rarity.Rare, 100 }, { Rarity.Epic, 1000 },
        };
        public static readonly Dictionary<Rarity, int> DailyCardQty = new Dictionary<Rarity, int>
        {
            { Rarity.Common, 10 }, { Rarity.Rare, 5 }, { Rarity.Epic, 1 },
        };
        public static readonly ShopChestOffer[] ShopChests =
        {
            new ShopChestOffer { Id = "shop-gold",  Chest = "gold",  Price = 160, Currency = Currency.Gems },
            new ShopChestOffer { Id = "shop-magic", Chest = "magic", Price = 500, Currency = Currency.Gems },
        };
        public static readonly ShopGoldOffer[] ShopGold =
        {
            new ShopGoldOffer { Id = "gold-s", Qty = 1000,  Price = 60,  Currency = Currency.Gems, Icon = "💰" },
            new ShopGoldOffer { Id = "gold-m", Qty = 10000, Price = 500, Currency = Currency.Gems, Icon = "💰" },
        };
        /// <summary>Packs de gemmes FICTIFS : le bouton crédite gratuitement en démo.</summary>
        public static readonly ShopGemsOffer[] ShopGems =
        {
            new ShopGemsOffer { Id = "gems-s", Qty = 80,   Label = "0,99 €", Icon = "💎" },
            new ShopGemsOffer { Id = "gems-m", Qty = 500,  Label = "4,99 €", Icon = "💎" },
            new ShopGemsOffer { Id = "gems-l", Qty = 1200, Label = "9,99 €", Icon = "💎" },
        };

        public const int StarterGold = 200;
        public const int StarterGems = 100;
        public const int StarterCardLevel = 1;
        public const string StarterColorSkin = "c-gelee";
        public const string StarterAccSkin = "a-none";
    }
}
