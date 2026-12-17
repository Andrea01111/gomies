// Persistance SQLite : comptes, identités, profils, jetons de renouvellement
// (hachés) et registre des parrainages survivent au redémarrage.
// Un seul fichier (GOMIES_DB, défaut gomies.db), mode WAL, une connexion
// partagée sous verrou : largement suffisant pour un nœud. Plusieurs nœuds :
// mêmes interfaces sur PostgreSQL (voir README).
using System;
using System.Collections.Generic;
using Gomies.Online.Server;
using Microsoft.Data.Sqlite;

namespace Gomies.ServerHost
{
    public sealed class SqliteStore : IAccountRepository, IProfileRepository, ISessionRepository, IReferralLedger, IDisposable
    {
        readonly SqliteConnection _db;
        readonly object _lock = new object();
        readonly ServerJson _json = ServerJson.Instance;
        SqliteTransaction _tx;

        public SqliteStore(string path)
        {
            _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = SqliteOpenMode.ReadWriteCreate, Pooling = false }.ToString());
            _db.Open();
            Exec("PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA busy_timeout=5000;");
            Exec(@"
CREATE TABLE IF NOT EXISTS accounts   (id TEXT PRIMARY KEY, json TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS identities (identity TEXT PRIMARY KEY, account_id TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS profiles   (account_id TEXT PRIMARY KEY, revision INTEGER NOT NULL, json TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS sessions   (hash TEXT PRIMARY KEY, account_id TEXT NOT NULL, provider TEXT NOT NULL, expires_at INTEGER NOT NULL, used INTEGER NOT NULL);
CREATE INDEX IF NOT EXISTS sessions_account ON sessions(account_id);
CREATE INDEX IF NOT EXISTS sessions_expiry  ON sessions(expires_at);
CREATE TABLE IF NOT EXISTS referral_codes (code TEXT PRIMARY KEY, account_id TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS referral_links (referee TEXT PRIMARY KEY, code TEXT NOT NULL, qualified INTEGER NOT NULL DEFAULT 0);
CREATE INDEX IF NOT EXISTS referral_links_code ON referral_links(code);");
        }

        public void Dispose() { lock (_lock) _db.Dispose(); }

        // ------------------------------------------------------------ comptes
        public AccountRecord Get(string accountId) =>
            accountId == null ? null : Json<AccountRecord>(Scalar("SELECT json FROM accounts WHERE id=$a", ("$a", accountId)));

        public AccountRecord FindByIdentity(string identity)
        {
            if (identity == null) return null;
            return Get(Scalar("SELECT account_id FROM identities WHERE identity=$i", ("$i", identity)));
        }

        public void Save(AccountRecord a)
        {
            lock (_lock)
            {
                using var tx = _tx = _db.BeginTransaction();
                try
                {
                    Exec("INSERT INTO accounts(id,json) VALUES($a,$j) ON CONFLICT(id) DO UPDATE SET json=excluded.json", ("$a", a.id), ("$j", _json.ToJson(a)));
                    foreach (var i in a.identities)
                        Exec("INSERT INTO identities(identity,account_id) VALUES($i,$a) ON CONFLICT(identity) DO UPDATE SET account_id=excluded.account_id", ("$i", i), ("$a", a.id));
                    tx.Commit();
                }
                finally { _tx = null; }
            }
        }

        // ------------------------------------------------------------ profils
        ProfileRecord IProfileRepository.Get(string accountId) =>
            Json<ProfileRecord>(Scalar("SELECT json FROM profiles WHERE account_id=$a", ("$a", accountId)));

        public void Save(string accountId, ProfileRecord r) =>
            Exec("INSERT INTO profiles(account_id,revision,json) VALUES($a,$r,$j) ON CONFLICT(account_id) DO UPDATE SET revision=excluded.revision, json=excluded.json",
                ("$a", accountId), ("$r", r.revision), ("$j", _json.ToJson(r)));

        // ------------------------------------------------------------ sessions (jetons de renouvellement hachés)
        RefreshRecord ISessionRepository.Get(string hash)
        {
            if (hash == null) return null;
            var list = Sessions("SELECT hash,account_id,provider,expires_at,used FROM sessions WHERE hash=$h", ("$h", hash));
            return list.Count > 0 ? list[0] : null;
        }

        public void Save(RefreshRecord r) =>
            Exec("INSERT INTO sessions(hash,account_id,provider,expires_at,used) VALUES($h,$a,$p,$e,$u) ON CONFLICT(hash) DO UPDATE SET used=excluded.used, expires_at=excluded.expires_at",
                ("$h", r.hash), ("$a", r.accountId), ("$p", r.provider ?? ""), ("$e", r.expiresAt), ("$u", r.used ? 1 : 0));

        public void Remove(string hash) => Exec("DELETE FROM sessions WHERE hash=$h", ("$h", hash));

        public List<RefreshRecord> ForAccount(string accountId) =>
            Sessions("SELECT hash,account_id,provider,expires_at,used FROM sessions WHERE account_id=$a", ("$a", accountId));

        public void RemoveAccount(string accountId) => Exec("DELETE FROM sessions WHERE account_id=$a", ("$a", accountId));

        public int Purge(long now) => Exec("DELETE FROM sessions WHERE expires_at < $n", ("$n", now));

        List<RefreshRecord> Sessions(string sql, params (string, object)[] args)
        {
            var list = new List<RefreshRecord>();
            lock (_lock)
            {
                using var cmd = Command(sql, args);
                using var r = cmd.ExecuteReader();
                while (r.Read())
                    list.Add(new RefreshRecord { hash = r.GetString(0), accountId = r.GetString(1), provider = r.GetString(2), expiresAt = r.GetInt64(3), used = r.GetInt64(4) != 0 });
            }
            return list;
        }

        // ------------------------------------------------------------ parrainage
        public void Register(string code, string accountId) =>
            Exec("INSERT OR IGNORE INTO referral_codes(code,account_id) VALUES($c,$a)", ("$c", code), ("$a", accountId));

        public string OwnerOf(string code) => code == null ? null : Scalar("SELECT account_id FROM referral_codes WHERE code=$c", ("$c", code));

        public void Link(string refereeId, string code) =>
            Exec("INSERT INTO referral_links(referee,code) VALUES($r,$c) ON CONFLICT(referee) DO UPDATE SET code=excluded.code", ("$r", refereeId), ("$c", code));

        public void Qualify(string refereeId) => Exec("UPDATE referral_links SET qualified=1 WHERE referee=$r", ("$r", refereeId));

        public int CountQualified(string code) =>
            int.Parse(Scalar("SELECT COUNT(*) FROM referral_links WHERE code=$c AND qualified=1", ("$c", code ?? "")) ?? "0");

        // ------------------------------------------------------------ outils
        SqliteCommand Command(string sql, (string name, object value)[] args)
        {
            var cmd = _db.CreateCommand();
            cmd.CommandText = sql;
            cmd.Transaction = _tx;
            foreach (var (n, v) in args) cmd.Parameters.AddWithValue(n, v ?? DBNull.Value);
            return cmd;
        }

        int Exec(string sql, params (string, object)[] args)
        {
            lock (_lock)
            {
                using var cmd = Command(sql, args);
                return cmd.ExecuteNonQuery();
            }
        }

        string Scalar(string sql, params (string, object)[] args)
        {
            lock (_lock)
            {
                using var cmd = Command(sql, args);
                var v = cmd.ExecuteScalar();
                return v == null || v is DBNull ? null : Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture);
            }
        }

        T Json<T>(string json) where T : class => json == null ? null : _json.FromJson<T>(json);
    }
}
