using System.Collections.Generic;
using NUnit.Framework;

namespace Gomies.Options.Tests
{
    public class LocTests
    {
        [TearDown] public void TearDown() => Loc.Reset();

        static void UseInline(string code, string fr, string other)
        {
            Loc.Use(code, c => c == "fr" ? fr : other);
        }

        [Test] public void Parse_KeyValue_CommentsEscapesAndErrors()
        {
            var errors = new List<string>();
            var t = StringTable.Parse("﻿# commentaire\r\n\r\na = Un\nb=Deux = deux\n  c = ligne\\nsuivante \\\\ fin\nmauvais\na = Encore\nd e = x\n", errors);
            Assert.AreEqual("Encore", t["a"]);
            Assert.AreEqual("Deux = deux", t["b"]);
            Assert.AreEqual("ligne\nsuivante \\ fin", t["c"]);
            Assert.IsFalse(t.ContainsKey("d e"));
            Assert.AreEqual(3, errors.Count, string.Join(" | ", errors)); // « mauvais », doublon « a », espace dans la clé
        }

        [Test] public void Placeholders_AreDetected()
        {
            CollectionAssert.AreEqual(new[] { 0, 1 }, StringTable.Placeholders("{1} / {0} cartes {x} {"));
        }

        [Test] public void Lookup_FallsBackToBaseThenKey()
        {
            UseInline("en", "a = A fr\nb = B fr", "a = A en");
            Assert.AreEqual("en", Loc.Language);
            Assert.AreEqual("A en", Loc.T("a"));
            Assert.AreEqual("B fr", Loc.T("b"));
            Assert.AreEqual("absente", Loc.T("absente"));
            Assert.AreEqual("secours", Loc.Or("absente", "secours"));
            Assert.IsTrue(Loc.HasOwn("a"));
            Assert.IsFalse(Loc.HasOwn("b"));
            Assert.IsTrue(Loc.Has("b"));
        }

        [Test] public void UnknownLanguage_UsesBase()
        {
            UseInline("xx", "a = A fr", "a = autre");
            Assert.AreEqual("fr", Loc.Language);
            Assert.AreEqual("A fr", Loc.T("a"));
        }

        [Test] public void Format_ReplacesIndexedArgs_AndFormatsNumbers()
        {
            UseInline("en", "", "");
            Assert.AreEqual("12,345 / x / {2} / {a}", Loc.Format("{0} / {1} / {2} / {a}", 12345, "x"));
            Assert.AreEqual("3.5", Loc.Format("{0}", 3.5f));
        }

        [Test] public void Numbers_PerLanguage()
        {
            UseInline("fr", "", "");
            Assert.AreEqual("999", Loc.Num(999));
            Assert.AreEqual("1 000", Loc.Num(1000));
            Assert.AreEqual("-12 345 678", Loc.Num(-12345678));
            Assert.AreEqual("3,5", Loc.Dec(3.5, 1));
            Assert.AreEqual("+30", Loc.Signed(30));
            Assert.AreEqual("-4", Loc.Signed(-4));
            UseInline("en", "", "");
            Assert.AreEqual("1,000", Loc.Num(1000));
            Assert.AreEqual("3.5", Loc.Dec(3.5, 1));
            UseInline("es", "", "");
            Assert.AreEqual("1000", Loc.Num(1000));       // RAE : pas de séparateur sur 4 chiffres
            Assert.AreEqual("12.345", Loc.Num(12345));
            Assert.AreEqual("3,5", Loc.Dec(3.5, 1));
        }

        [Test] public void Plural_PerLanguageRule()
        {
            const string table = "c.one = {0} carte\nc.other = {0} cartes";
            UseInline("fr", table, table);
            Assert.AreEqual("0 carte", Loc.P("c", 0));     // français : 0 au singulier
            Assert.AreEqual("1 carte", Loc.P("c", 1));
            Assert.AreEqual("2 cartes", Loc.P("c", 2));
            UseInline("en", table, "c.one = {0} card\nc.other = {0} cards");
            Assert.AreEqual("0 cards", Loc.P("c", 0));     // anglais : 0 au pluriel
            Assert.AreEqual("1 card", Loc.P("c", 1));
            Assert.AreEqual("1,200 cards", Loc.P("c", 1200));
        }

        [Test] public void Plural_ExtraArgs_AndMissingForms()
        {
            UseInline("fr", "p.other = {1} / {0}\nq = seul {0}", "");
            Assert.AreEqual("3 / 10", Loc.P("p", 10, 3));
            Assert.AreEqual("3 / 1", Loc.P("p", 1, 3)); // pas de .one : .other
            Assert.AreEqual("seul 2", Loc.P("q", 2));   // ni .one ni .other : la clé nue
        }

        [Test] public void Durations_And_Ago_FromRealTables()
        {
            TestTables.Use("fr");
            Assert.AreEqual("45 s", Loc.Duration(44_100));
            Assert.AreEqual("0 s", Loc.Duration(-5));
            Assert.AreEqual("2 min 05", Loc.Duration(125_000));
            Assert.AreEqual("12 min", Loc.Duration(12 * 60_000));
            Assert.AreEqual("2 h 05", Loc.Duration((2 * 60 + 5) * 60_000L));
            Assert.AreEqual("1 j 3 h", Loc.Duration(27 * 3_600_000L));
            Assert.AreEqual("à l'instant", Loc.Ago(0, 30_000));
            Assert.AreEqual("il y a 5 min", Loc.Ago(0, 5 * 60_000));
            Assert.AreEqual("il y a 2 j", Loc.Ago(0, 50 * 3_600_000L));
            TestTables.Use("en");
            Assert.AreEqual("2h 05", Loc.Duration((2 * 60 + 5) * 60_000L));
            Assert.AreEqual("1d 3h", Loc.Duration(27 * 3_600_000L));
            Assert.AreEqual("5 min ago", Loc.Ago(0, 5 * 60_000));
            Assert.AreEqual("12%", Loc.Pct(12));
            TestTables.Use("es");
            Assert.AreEqual("hace 3 h", Loc.Ago(0, 3 * 3_600_000L));
            Assert.AreEqual("12 %", Loc.Pct(12));
        }

        [Test] public void Slug_StripsAccentsAndPunctuation()
        {
            Assert.AreEqual("pas_assez_d_or", Loc.Slug("Pas assez d’or"));
            Assert.AreEqual("pas_assez_d_or", Loc.Slug("Pas assez d'or"));
            Assert.AreEqual("un_coffre_est_deja_en_cours_d_ouverture", Loc.Slug("Un coffre est déjà en cours d’ouverture"));
            Assert.AreEqual("quete_inconnue", Loc.Slug("  Quête inconnue ! "));
            Assert.AreEqual("coeur", Loc.Slug("Cœur"));
        }

        [Test] public void Error_TranslatesKnownMessages_KeepsOthers()
        {
            TestTables.Use("en");
            Assert.AreEqual("Not enough gold", Loc.Error("Pas assez d’or"));
            Assert.AreEqual("Serveur injoignable (x)", Loc.Error("Serveur injoignable (x)"));
            Assert.IsNull(Loc.Error(null));
        }

        [Test] public void Changed_FiresOnlyWhenLanguageChanges()
        {
            int n = 0;
            Loc.Changed += () => n++;
            TestTables.Use("fr");
            TestTables.Use("fr");
            TestTables.Use("es");
            Assert.AreEqual(2, n); // premier chargement + passage à l'espagnol
        }
    }
}
