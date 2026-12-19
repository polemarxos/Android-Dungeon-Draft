using System;
using System.Security.Cryptography;
using System.Text;

namespace DungeonDraft
{
    /// <summary>
    /// Accounts for the cloud save, done entirely on the phone (the board-games server is a plain message
    /// broker without logins). An account is a retained record at acct/&lt;id&gt;: a random data key, sealed once
    /// with the password and once with the recovery key. Saves at save/&lt;id&gt; are sealed with the data key.
    /// Seal = AES-256-CBC + HMAC-SHA256 (encrypt then MAC); keys come from PBKDF2-SHA256.
    /// </summary>
    public static class CloudCrypto
    {
        public const int Iterations = 60000;
        const string KeyAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

        [Serializable]
        public class Account
        {
            public int v = 1;
            public string salt, wrapP;        // data key sealed with the password
            public string rsalt, wrapR;       // data key sealed with the recovery key
            public int iter = Iterations;
            public long t;
        }

        /// <summary>Usernames: 3–16 letters, digits or _ ; case doesn't matter.</summary>
        public static string CleanUser(string u)
        {
            var sb = new StringBuilder();
            foreach (char c in (u ?? "").Trim().ToLowerInvariant())
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_') sb.Append(c);
            return sb.ToString();
        }
        public static bool ValidUser(string u) => u != null && u.Length >= 3 && u.Length <= 16 && u == CleanUser(u);

        /// <summary>The account's id on the server: a hash of the username, so the name itself isn't a topic.</summary>
        public static string UserId(string user)
        {
            using (var h = SHA256.Create())
            {
                var b = h.ComputeHash(Encoding.UTF8.GetBytes("dungeondraft-user:" + CleanUser(user)));
                var sb = new StringBuilder();
                for (int i = 0; i < 12; i++) sb.Append(b[i].ToString("x2"));
                return sb.ToString();
            }
        }

        public static byte[] Random(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }

        public static string NewRecoveryKey()
        {
            var b = Random(16);
            var sb = new StringBuilder();
            for (int i = 0; i < 16; i++) { if (i > 0 && i % 4 == 0) sb.Append('-'); sb.Append(KeyAlphabet[b[i] % KeyAlphabet.Length]); }
            return sb.ToString();
        }
        public static string CleanRecovery(string k)
        {
            var sb = new StringBuilder();
            foreach (char c in (k ?? "").ToUpperInvariant()) if (KeyAlphabet.IndexOf(c) >= 0) sb.Append(c);
            return sb.ToString();
        }

        static byte[] Derive(string secret, byte[] salt, int iter)
        {
            using (var kdf = new Rfc2898DeriveBytes(Encoding.UTF8.GetBytes(secret), salt, iter, HashAlgorithmName.SHA256))
                return kdf.GetBytes(32);
        }

        static void Split(byte[] key, out byte[] enc, out byte[] mac)
        {
            using (var h = SHA256.Create())
            {
                enc = h.ComputeHash(Concat(Encoding.UTF8.GetBytes("enc"), key));
                mac = h.ComputeHash(Concat(Encoding.UTF8.GetBytes("mac"), key));
            }
        }

        static byte[] Concat(byte[] a, byte[] b) { var r = new byte[a.Length + b.Length]; Buffer.BlockCopy(a, 0, r, 0, a.Length); Buffer.BlockCopy(b, 0, r, a.Length, b.Length); return r; }

        /// <summary>Encrypts and authenticates: "iv.ciphertext.mac" in base64.</summary>
        public static string Seal(byte[] key, byte[] plain)
        {
            Split(key, out var ek, out var mk);
            var iv = Random(16);
            byte[] ct;
            using (var aes = Aes.Create())
            {
                aes.Key = ek; aes.IV = iv; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                using (var e = aes.CreateEncryptor()) ct = e.TransformFinalBlock(plain, 0, plain.Length);
            }
            byte[] tag;
            using (var h = new HMACSHA256(mk)) tag = h.ComputeHash(Concat(iv, ct));
            return Convert.ToBase64String(iv) + "." + Convert.ToBase64String(ct) + "." + Convert.ToBase64String(tag);
        }

        /// <summary>Opens a sealed value; null if the key is wrong or the data was changed.</summary>
        public static byte[] Open(byte[] key, string sealedText)
        {
            try
            {
                var p = (sealedText ?? "").Split('.');
                if (p.Length != 3) return null;
                var iv = Convert.FromBase64String(p[0]); var ct = Convert.FromBase64String(p[1]); var tag = Convert.FromBase64String(p[2]);
                Split(key, out var ek, out var mk);
                byte[] want;
                using (var h = new HMACSHA256(mk)) want = h.ComputeHash(Concat(iv, ct));
                if (want.Length != tag.Length) return null;
                int diff = 0;
                for (int i = 0; i < want.Length; i++) diff |= want[i] ^ tag[i];
                if (diff != 0) return null;
                using (var aes = Aes.Create())
                {
                    aes.Key = ek; aes.IV = iv; aes.Mode = CipherMode.CBC; aes.Padding = PaddingMode.PKCS7;
                    using (var d = aes.CreateDecryptor()) return d.TransformFinalBlock(ct, 0, ct.Length);
                }
            }
            catch { return null; }
        }

        public static string SealText(byte[] key, string text) => Seal(key, Encoding.UTF8.GetBytes(text));
        public static string OpenText(byte[] key, string sealedText) { var b = Open(key, sealedText); return b == null ? null : Encoding.UTF8.GetString(b); }

        /// <summary>A new account: returns the record to publish, the data key and the recovery key to show once. Slow (key stretching): run off the main thread.</summary>
        public static Account Create(string password, out byte[] dataKey, out string recoveryKey)
        {
            dataKey = Random(32);
            recoveryKey = NewRecoveryKey();
            var a = new Account { t = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
            var salt = Random(16); var rsalt = Random(16);
            a.salt = Convert.ToBase64String(salt); a.rsalt = Convert.ToBase64String(rsalt);
            a.wrapP = Seal(Derive(password, salt, a.iter), dataKey);
            a.wrapR = Seal(Derive(CleanRecovery(recoveryKey), rsalt, a.iter), dataKey);
            return a;
        }

        /// <summary>The data key, or null for a wrong password. Slow: run off the main thread.</summary>
        public static byte[] SignIn(Account a, string password)
        {
            if (a == null || string.IsNullOrEmpty(a.salt)) return null;
            return Open(Derive(password, Convert.FromBase64String(a.salt), a.iter), a.wrapP);
        }

        /// <summary>Recovery: the recovery key opens the data key, which is sealed again with a new password. Null if the key is wrong.</summary>
        public static Account Recover(Account a, string recoveryKey, string newPassword, out byte[] dataKey)
        {
            dataKey = null;
            if (a == null || string.IsNullOrEmpty(a.rsalt)) return null;
            dataKey = Open(Derive(CleanRecovery(recoveryKey), Convert.FromBase64String(a.rsalt), a.iter), a.wrapR);
            if (dataKey == null) return null;
            var salt = Random(16);
            var n = new Account { salt = Convert.ToBase64String(salt), rsalt = a.rsalt, wrapR = a.wrapR, iter = a.iter, t = DateTimeOffset.UtcNow.ToUnixTimeSeconds() };
            n.wrapP = Seal(Derive(newPassword, salt, n.iter), dataKey);
            return n;
        }
    }
}
