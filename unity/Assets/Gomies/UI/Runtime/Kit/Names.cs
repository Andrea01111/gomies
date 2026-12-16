using Gomies.Core;
using Gomies.Meta;
using Gomies.Options;

namespace Gomies.UI
{
    /// <summary>
    /// Noms du catalogue de la méta traduits par identifiant (card.&lt;id&gt;.name, league.&lt;id&gt;…).
    /// Si la clé manque, le texte français de Meta/Data/Catalog.cs est affiché.
    /// </summary>
    public static class Names
    {
        public static string Card(CardDef c) => Loc.Or("card." + c.Id + ".name", c.Name);
        public static string CardDesc(CardDef c) => Loc.Or("card." + c.Id + ".desc", c.Desc);
        public static string CardStat(CardDef c) => Loc.Or("card." + c.Id + ".stat", c.Stat);
        public static string League(LeagueDef l) => Loc.Or("league." + l.Id, l.Name);
        public static string Chest(string id) =>
            Loc.Or("chest." + id, Catalog.Chests.TryGetValue(id ?? "", out var c) ? c.Name : Loc.T("common.chest"));
        public static string Skin(SkinDef s) => Loc.Or("skin." + s.Id, s.Name);
        public static string SkinUnlock(SkinDef s) => s.Unlock == null ? null : Loc.Or("skin." + s.Id + ".unlock", s.Unlock);
        public static string Rarity(Rarity r) => Loc.Or("rarity." + r.ToString().ToLowerInvariant(), Catalog.Rarities[r].Name);
        public static string Tier(int index) => Loc.Or("tier." + index, Tiers.Get(index).Name);

        public static string Quest(QuestDef q) =>
            q.Goal == QuestGoal.ReachTier
                ? (Loc.Has("quest." + q.Id) ? Loc.T("quest." + q.Id, Tier(Quests.ReachTierIndex)) : q.Title)
                : Loc.Or("quest." + q.Id, q.Title);

        public static string GemsPrice(ShopGemsOffer o) => Loc.Or("price." + o.Id, o.Label);
    }
}
