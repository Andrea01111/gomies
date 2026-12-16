using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Gomies.Core;
using Gomies.Meta;
using NUnit.Framework;

namespace Gomies.Options.Tests
{
    /// <summary>Cohérence des fichiers de textes : chaque langue a toutes les clés, avec les mêmes paramètres.</summary>
    public class TablesTests
    {
        [TearDown] public void TearDown() => Loc.Reset();

        static IEnumerable<string> Codes => Languages.All.Select(l => l.Code);

        static Dictionary<string, string> Base => TestTables.Parse(Languages.Base);

        [Test] public void EveryLanguageHasAFile_WithoutSyntaxErrors([ValueSource(nameof(Codes))] string code)
        {
            var errors = new List<string>();
            var t = TestTables.Parse(code, errors);
            Assert.IsNotNull(TestTables.Read(code), "fichier manquant : " + code + ".txt");
            CollectionAssert.IsEmpty(errors, code + ".txt : " + string.Join(" | ", errors));
            Assert.IsTrue(t.ContainsKey("app.name"));
        }

        [Test] public void EveryLanguageHasExactlyTheBaseKeys([ValueSource(nameof(Codes))] string code)
        {
            var b = Base;
            var t = TestTables.Parse(code);
            var missing = b.Keys.Where(k => !t.ContainsKey(k)).ToList();
            var extra = t.Keys.Where(k => !b.ContainsKey(k)).ToList();
            CollectionAssert.IsEmpty(missing, code + ".txt, clés manquantes : " + string.Join(", ", missing));
            CollectionAssert.IsEmpty(extra, code + ".txt, clés inconnues de fr.txt : " + string.Join(", ", extra));
        }

        [Test] public void PlaceholdersMatchTheBase([ValueSource(nameof(Codes))] string code)
        {
            var b = Base;
            var t = TestTables.Parse(code);
            var wrong = new List<string>();
            foreach (var kv in t)
            {
                if (!b.TryGetValue(kv.Key, out var bv)) continue;
                var mine = StringTable.Placeholders(kv.Value);
                var theirs = StringTable.Placeholders(bv);
                // pluriel « one » : le nombre {0} peut être écrit en toutes lettres (« one card »)
                if (kv.Key.EndsWith(".one")) mine.Add(0);
                if (kv.Key.EndsWith(".one")) theirs.Add(0);
                if (!mine.SetEquals(theirs)) wrong.Add(kv.Key);
            }
            CollectionAssert.IsEmpty(wrong, code + ".txt, paramètres {n} différents de fr.txt : " + string.Join(", ", wrong));
        }

        [Test] public void NoEmptyValues([ValueSource(nameof(Codes))] string code)
        {
            var empty = TestTables.Parse(code).Where(kv => kv.Value.Length == 0).Select(kv => kv.Key).ToList();
            CollectionAssert.IsEmpty(empty, code + ".txt, valeurs vides : " + string.Join(", ", empty));
        }

        [Test] public void PluralKeysComeInPairs()
        {
            var b = Base;
            foreach (var k in b.Keys.Where(k => k.EndsWith(".one")))
                Assert.IsTrue(b.ContainsKey(k.Substring(0, k.Length - 4) + ".other"), k + " sans .other");
        }

        [Test] public void CatalogIsFullyKeyed()
        {
            var b = Base;
            var need = new List<string>();
            foreach (var c in Catalog.Cards) need.AddRange(new[] { "card." + c.Id + ".name", "card." + c.Id + ".desc", "card." + c.Id + ".stat" });
            foreach (var l in Catalog.Leagues) need.Add("league." + l.Id);
            foreach (var id in Catalog.Chests.Keys) need.Add("chest." + id);
            foreach (var s in Catalog.Skins)
            {
                need.Add("skin." + s.Id);
                if (s.Unlock != null) need.Add("skin." + s.Id + ".unlock");
            }
            foreach (var g in Catalog.ShopGems) need.Add("price." + g.Id);
            foreach (var q in Quests.Pool) need.Add("quest." + q.Id);
            foreach (Rarity r in System.Enum.GetValues(typeof(Rarity))) need.Add("rarity." + r.ToString().ToLowerInvariant());
            for (int i = 0; i < Tiers.Count; i++) need.Add("tier." + i);
            var missing = need.Where(k => !b.ContainsKey(k)).ToList();
            CollectionAssert.IsEmpty(missing, "fr.txt, entrées du catalogue manquantes : " + string.Join(", ", missing));
        }

        /// <summary>Le français de fr.txt reste celui de Catalog.cs (sinon l'un des deux a été modifié seul).</summary>
        [Test] public void BaseTableMatchesCatalogFrench()
        {
            var b = Base;
            var diff = new List<string>();
            void Check(string key, string catalog) { if (b.TryGetValue(key, out var v) && v != catalog) diff.Add(key + " : « " + v + " » ≠ « " + catalog + " »"); }
            foreach (var c in Catalog.Cards) { Check("card." + c.Id + ".name", c.Name); Check("card." + c.Id + ".desc", c.Desc); Check("card." + c.Id + ".stat", c.Stat); }
            foreach (var l in Catalog.Leagues) Check("league." + l.Id, l.Name);
            foreach (var kv in Catalog.Chests) Check("chest." + kv.Key, kv.Value.Name);
            foreach (var s in Catalog.Skins) { Check("skin." + s.Id, s.Name); if (s.Unlock != null) Check("skin." + s.Id + ".unlock", s.Unlock); }
            foreach (var g in Catalog.ShopGems) Check("price." + g.Id, g.Label);
            foreach (var kv in Catalog.Rarities) Check("rarity." + kv.Key.ToString().ToLowerInvariant(), kv.Value.Name);
            for (int i = 0; i < Tiers.Count; i++) Check("tier." + i, Tiers.Get(i).Name);
            foreach (var q in Quests.Pool)
                Check("quest." + q.Id, q.Goal == QuestGoal.ReachTier ? q.Title.Replace(Tiers.Get(Quests.ReachTierIndex).Name, "{0}") : q.Title);
            CollectionAssert.IsEmpty(diff, string.Join("\n", diff));
        }

        /// <summary>Chaque message d'erreur des règles de la méta (RuleResult.Fail) a sa clé err.*.</summary>
        [Test] public void EveryMetaRuleErrorHasAKey()
        {
            var b = Base;
            var lit = new Regex("\"([^\"]+)\"");
            var messages = new SortedSet<string>();
            foreach (var file in Directory.GetFiles(TestTables.MetaData, "*.cs"))
                foreach (var line in File.ReadAllLines(file))
                    if (line.Contains("RuleResult.Fail("))
                        foreach (Match m in lit.Matches(line)) messages.Add(m.Groups[1].Value);
            Assert.Greater(messages.Count, 10, "messages d'erreur introuvables dans " + TestTables.MetaData);
            var missing = messages.Where(msg => !b.ContainsKey(Loc.ErrorKey(msg))).Select(msg => Loc.ErrorKey(msg) + " = " + msg).ToList();
            CollectionAssert.IsEmpty(missing, "fr.txt, à ajouter :\n" + string.Join("\n", missing));
            foreach (var msg in messages) Assert.AreEqual(msg, b[Loc.ErrorKey(msg)], "fr.txt doit reprendre le message tel quel");
        }

        /// <summary>Messages d'erreur du parrainage montrés au joueur (service, serveur simulé, règles du code) : chacun a sa clé err.*.</summary>
        [Test] public void EveryReferralErrorHasAKey()
        {
            var b = Base;
            var lit = new Regex("\"([^\"]+)\"");
            var messages = new SortedSet<string>();
            foreach (var file in Directory.GetFiles(TestTables.ReferralCore, "*.cs"))
                foreach (var line in File.ReadAllLines(file))
                    if (line.Contains("Fail(\""))
                        foreach (Match m in lit.Matches(line)) messages.Add(m.Groups[1].Value);
            // règles du code (Meta/Data/Referrals.cs) : messages fixes renvoyés tels quels
            foreach (var line in File.ReadAllLines(Path.Combine(TestTables.MetaData, "Referrals.cs")))
                if (line.Contains("return \"") && !line.Contains("+"))
                    foreach (Match m in lit.Matches(line)) messages.Add(m.Groups[1].Value);
            messages.Add("Le code fait " + Referrals.CodeLength + " caractères");
            messages.Add("Pas de 0, O, 1 ni I dans un code");
            Assert.Greater(messages.Count, 8, "messages d'erreur introuvables dans " + TestTables.ReferralCore);
            var missing = messages.Where(msg => !b.ContainsKey(Loc.ErrorKey(msg))).Select(msg => Loc.ErrorKey(msg) + " = " + msg).ToList();
            CollectionAssert.IsEmpty(missing, "fr.txt, à ajouter :\n" + string.Join("\n", missing));
            foreach (var msg in messages) Assert.AreEqual(msg, b[Loc.ErrorKey(msg)], "fr.txt doit reprendre le message tel quel");
        }
    }
}
