using System;
using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    /// <summary>Progress kept between runs: Souls, unlocks, records.</summary>
    [Serializable]
    public class Meta
    {
        public int souls;
        public int totalSouls;
        public List<string> unlocks = new List<string>();
        public int runs, wins, bestFloor;
        public bool sound = true, fast;
        public bool seenHelp;
        public List<int> sanctum = new List<int>();          // level per Db.Sanctum entry
        public string tiles = "tiles_crypt", frame = "frame_plain";
        public List<string> heroLooks = new List<string>();  // chosen hero colour ids
        public int ascWon = -1;                              // highest Ascension level won (-1: no win yet)
        public int asc;                                      // Ascension chosen for the next run
        public List<string> discovered = new List<string>(); // combo kinds found (combo book)
        public bool tutorialDone;
        public int gfx;                                      // 0 auto, 1 low, 2 high
        public bool boardCam;                                // true: keep the board view during the walk

        public bool Has(string id) => unlocks.Contains(id);

        public int Level(string sanctumId)
        {
            int i = Db.Sanctum.FindIndex(x => x.id == sanctumId);
            return i >= 0 && i < sanctum.Count ? sanctum[i] : 0;
        }

        public void SetLevel(string sanctumId, int level)
        {
            int i = Db.Sanctum.FindIndex(x => x.id == sanctumId);
            if (i < 0) return;
            while (sanctum.Count < Db.Sanctum.Count) sanctum.Add(0);
            sanctum[i] = level;
        }

        public bool OwnsCos(CosmeticDef c) => c.cost == 0 || Has("cos:" + c.id);
        public int MaxAscension => Mathf.Min(GameInfo.MaxAscension, ascWon + 1);

        public string HeroLook(string hero)
        {
            foreach (var l in heroLooks) { var c = Db.Cos(l); if (c != null && c.hero == hero) return l; }
            return hero + "_default";
        }

        public void SetHeroLook(string hero, string id)
        {
            heroLooks.RemoveAll(l => { var c = Db.Cos(l); return c == null || c.hero == hero; });
            heroLooks.Add(id);
        }

        /// <summary>Old saves: the three cheap perk unlocks become Sanctum levels; a past win opens Ascension 1.</summary>
        void Migrate()
        {
            while (sanctum.Count < Db.Sanctum.Count) sanctum.Add(0);
            if (unlocks.Remove("perk:hp")) SetLevel("vitality", Mathf.Max(Level("vitality"), 3));
            if (unlocks.Remove("perk:gold")) SetLevel("purse", Mathf.Max(Level("purse"), 2));
            if (unlocks.Remove("perk:hand")) SetLevel("hand", 1);
            if (wins > 0 && ascWon < 0) ascWon = 0;
            if (runs > 0) tutorialDone = true;
            if (string.IsNullOrEmpty(tiles) || Db.Cos(tiles) == null) tiles = "tiles_crypt";
            if (string.IsNullOrEmpty(frame) || Db.Cos(frame) == null) frame = "frame_plain";
            asc = Mathf.Clamp(asc, 0, MaxAscension);
        }

        const string Key = "dd_meta_v1";
        public static Meta Load()
        {
            try
            {
                string s = PlayerPrefs.GetString(Key, "");
                if (!string.IsNullOrEmpty(s))
                {
                    var m = JsonUtility.FromJson<Meta>(s) ?? new Meta();
                    m.Migrate();
                    return m;
                }
            }
            catch (Exception e) { Debug.LogWarning("[DungeonDraft] meta load failed: " + e.Message); }
            var fresh = new Meta();
            fresh.Migrate();
            return fresh;
        }
        public void Save() { PlayerPrefs.SetString(Key, JsonUtility.ToJson(this)); PlayerPrefs.Save(); }

        public bool CardAvailable(CardDef c) => c.unlock == 0 || Has("card:" + c.id);
        public bool GearAvailable(GearDef g) => g.unlock == 0 || Has("gear:" + g.id);
        public bool HeroAvailable(HeroDef h) => h.unlock == 0 || Has("hero:" + h.id);
    }

    [Serializable]
    public class RunState
    {
        public string hero = "rogue";
        public int baseMaxHp, hp, baseAtk, baseDef, baseSpd;
        public int gold, xp, level = 1;
        public int floor = 1;
        public int weaponBonus;
        public int poison;
        public int extraDraw;
        public int souls;
        public int seed;
        public int pendingPerks;
        public int kills;
        public string phase = "build";          // build, reward, camp
        public List<string> deck = new List<string>();
        public List<string> hand = new List<string>();
        public List<string> placed = new List<string>();   // rooms already on this floor's grid: "x,y,id" (kept if the app closes mid-build)
        public string[] gear = { "", "", "" };
        public List<string> pack = new List<string>();
        public List<string> perks = new List<string>();
        public List<string> offer = new List<string>();   // card reward choices
        public List<string> shop = new List<string>();    // camp gear for sale
        public List<string> shopCards = new List<string>();
        public bool removedCard, boughtCard;
        public List<string> perkOffer = new List<string>();
        // set from the Sanctum and Ascension when the run starts
        public int asc;
        public int restBase = 12, packSize = GameInfo.PackSize, rerolls, perkChoices = 2, revives, traderSlots, handBonus;
        public float soulMul = 1f;
        public int rewardSalt;
        public bool tutorial;
        public int tutStep;

        public HeroDef H => Db.Hero(hero);

        public GearDef Eq(Slot s)
        {
            string id = gear[(int)s];
            return !string.IsNullOrEmpty(id) && Db.Gear.TryGetValue(id, out var g) ? g : null;
        }

        public bool HasGear(string id) { foreach (var g in gear) if (g == id) return true; return false; }
        public int PerkCount(string id) { int n = 0; foreach (var p in perks) if (p == id) n++; return n; }
        public bool HasPerk(string id) => perks.Contains(id);

        int GearSum(Func<GearDef, int> f) { int s = 0; for (int i = 0; i < 3; i++) { var g = Eq((Slot)i); if (g != null) s += f(g); } return s; }

        public int MaxHp => Mathf.Max(1, baseMaxHp + GearSum(g => g.hp));
        public int Atk => Mathf.Max(1, baseAtk + GearSum(g => g.atk) + weaponBonus);
        public int Def => Mathf.Max(0, baseDef + GearSum(g => g.def));
        public int Spd => Mathf.Max(0, baseSpd + GearSum(g => g.spd));
        public float GoldMul => 1f + (HasGear("lucky_coin") ? 0.25f : 0f) + (HasGear("greedy_ring") ? 0.5f : 0f) + 0.2f * PerkCount("greedy");
        public int XpNeed => 10 + 6 * (level - 1);
        public bool BossFloor => floor == 5 || floor == 10;
        public string BossId => floor == 10 ? "boss_lich" : floor == 5 ? "boss_warden" : null;
        public int DangerTarget => 3 + floor + (asc >= 10 ? 2 : 0);
        public int PackSize => packSize;
        public bool Asc(int level) => asc >= level;
        public int Price(int basePrice) => Asc(7) ? Mathf.RoundToInt(basePrice * 1.25f) : basePrice;

        public void ClampHp() { hp = Mathf.Clamp(hp, 0, MaxHp); }

        public static RunState New(HeroDef h, Meta meta, int seed = 0)
        {
            int asc = Mathf.Clamp(meta.asc, 0, meta.MaxAscension);
            var r = new RunState
            {
                hero = h.id,
                baseMaxHp = h.hp + 2 * meta.Level("vitality"),
                baseAtk = h.atk, baseDef = h.def, baseSpd = h.spd,
                gold = 8 * meta.Level("purse"),
                seed = seed != 0 ? seed : UnityEngine.Random.Range(1, 999999),
                asc = asc,
                restBase = 12 - 2 * meta.Level("rest"),
                packSize = GameInfo.PackSize + meta.Level("pack"),
                rerolls = meta.Level("reroll"),
                perkChoices = 2 + meta.Level("wisdom"),
                revives = meta.Level("revive"),
                traderSlots = meta.Level("trader"),
                handBonus = meta.Level("hand"),
                soulMul = (1f + 0.1f * asc) * (1f + 0.05f * meta.Level("harvest")),
            };
            for (int i = 0; i < 3; i++) r.gear[i] = h.gear[i] ?? "";
            r.deck.AddRange(h.deck);
            if (asc >= 2) r.deck.Add("haunted_corridor");
            if (asc >= 8) r.deck.Add("cursed_idol");
            r.hp = r.MaxHp;
            return r;
        }

        const string Key = "dd_run_v1";
        public static bool Exists => PlayerPrefs.HasKey(Key);
        public static RunState Load()
        {
            try
            {
                var r = JsonUtility.FromJson<RunState>(PlayerPrefs.GetString(Key, ""));
                if (r != null && r.gear != null && r.gear.Length == 3 && r.deck != null && r.deck.Count > 0) return r;
            }
            catch (Exception e) { Debug.LogWarning("[DungeonDraft] run load failed: " + e.Message); }
            return null;
        }
        public void Save() { PlayerPrefs.SetString(Key, JsonUtility.ToJson(this)); PlayerPrefs.Save(); }
        public static void Clear() { PlayerPrefs.DeleteKey(Key); PlayerPrefs.Save(); }

        /// <summary>Gives XP; returns the number of levels gained.</summary>
        public int AddXp(int amount)
        {
            xp += amount;
            int lv = 0;
            while (xp >= XpNeed)
            {
                xp -= XpNeed;
                level++;
                baseMaxHp += 3;
                hp += 3;
                baseAtk += 1;
                pendingPerks++;
                lv++;
            }
            return lv;
        }

        public void ApplyPerk(string id)
        {
            perks.Add(id);
            switch (id)
            {
                case "tough": baseMaxHp += 6; hp += 6; break;
                case "strong": baseAtk += 1; break;
                case "guard": baseDef += 1; break;
                case "swift": baseSpd += 1; break;
            }
            ClampHp();
        }

        /// <summary>Puts found gear into the backpack. Returns false (and sells it) when the pack is full.</summary>
        public bool Stash(string gearId)
        {
            if (pack.Count < PackSize) { pack.Add(gearId); return true; }
            gold += Db.Gear[gearId].price / 2;
            return false;
        }

        public void Equip(int packIndex)
        {
            if (packIndex < 0 || packIndex >= pack.Count) return;
            var g = Db.Gear[pack[packIndex]];
            string old = gear[(int)g.slot];
            gear[(int)g.slot] = g.id;
            pack.RemoveAt(packIndex);
            if (!string.IsNullOrEmpty(old)) pack.Insert(Mathf.Min(packIndex, pack.Count), old);
            ClampHp();
        }

        public void Unequip(Slot s)
        {
            string old = gear[(int)s];
            if (string.IsNullOrEmpty(old) || pack.Count >= PackSize) return;
            gear[(int)s] = "";
            pack.Add(old);
            ClampHp();
        }

        public void SellPack(int i)
        {
            if (i < 0 || i >= pack.Count) return;
            gold += Db.Gear[pack[i]].price / 2;
            pack.RemoveAt(i);
        }

        public System.Random Rng(int salt) => new System.Random(seed * 31 + floor * 7919 + salt);

        // ---------- Floor setup ----------
        public void DrawHand(Meta meta)
        {
            var rng = Rng(1);
            var pool = new List<string>(deck);
            Shuffle(pool, rng);
            hand.Clear();
            int n = GameInfo.HandSize + handBonus + extraDraw;
            extraDraw = 0;
            for (int i = 0; i < pool.Count && hand.Count < n; i++) hand.Add(pool[i]);
            placed.Clear();
            // a hand needs enough rooms to reach the exit (3 in a straight line)
            phase = "build";
        }

        /// <summary>Curses join the deck as the dungeon gets deeper.</summary>
        public string CurseForFloor()
        {
            switch (floor)
            {
                case 3: return "haunted_corridor";
                case 6: return "cursed_idol";
                case 8: return "darkness";
                default: return null;
            }
        }

        public void MakeRewards(Meta meta)
        {
            var rng = Rng(2 + rewardSalt * 101);
            offer.Clear();
            var pool = new List<CardDef>();
            foreach (var c in Db.CardList) if (c.weight > 0 && meta.CardAvailable(c)) pool.Add(c);
            int choices = Asc(6) ? 2 : 3;
            for (int k = 0; k < choices && pool.Count > 0; k++)
            {
                var c = PickWeighted(pool, rng);
                offer.Add(c.id);
                pool.Remove(c);
            }
            perkOffer.Clear();
            if (pendingPerks > 0) MakePerkOffer();
        }

        public void MakePerkOffer()
        {
            var rng = Rng(3 + level * 13);
            var pool = new List<PerkDef>();
            foreach (var p in Db.Perks) if (PerkCount(p.id) < p.maxPicks) pool.Add(p);
            Shuffle(pool, rng);
            perkOffer.Clear();
            for (int i = 0; i < perkChoices && i < pool.Count; i++) perkOffer.Add(pool[i].id);
        }

        public void MakeShop(Meta meta)
        {
            var rng = Rng(4);
            shop.Clear();
            shopCards.Clear();
            removedCard = false;
            boughtCard = false;
            for (int i = 0; i < 2 + (traderSlots >= 1 ? 1 : 0); i++)
            {
                var g = RollGear(meta, rng, floor >= 6 ? 1 : 0, 2);
                if (g != null && !shop.Contains(g.id)) shop.Add(g.id);
            }
            var pool = new List<CardDef>();
            foreach (var c in Db.CardList) if (c.weight > 0 && meta.CardAvailable(c)) pool.Add(c);
            for (int k = 0; k < 2 + (traderSlots >= 2 ? 1 : 0) && pool.Count > 0; k++)
            {
                var c = PickWeighted(pool, rng);
                shopCards.Add(c.id);
                pool.Remove(c);
            }
        }

        public int CardPrice(CardDef c) => Price(c.type == CardType.Monster ? 12 : 18);
        public int GearPrice(GearDef g) => Price(g.price);
        public int RemovePrice => Price(15);
        public int HealPrice => Mathf.Max(2, restBase) * (Asc(3) ? 2 : 1);

        /// <summary>New card choices after a floor (Sanctum: Second Look).</summary>
        public bool Reroll(Meta meta)
        {
            if (rerolls <= 0 || offer.Count == 0) return false;
            rerolls--;
            rewardSalt++;
            var keepPerks = new List<string>(perkOffer);
            MakeRewards(meta);
            perkOffer.Clear();
            perkOffer.AddRange(keepPerks);
            return true;
        }

        /// <summary>Random gear between minR and maxR (inclusive), weighted towards the low end.</summary>
        public static GearDef RollGear(Meta meta, System.Random rng, int minR, int maxR)
        {
            int r = minR;
            while (r < maxR && rng.NextDouble() < 0.33) r++;
            for (int tries = 0; tries < 4; tries++)
            {
                var list = new List<GearDef>();
                foreach (var g in Db.GearList) if ((int)g.rarity == r && meta.GearAvailable(g)) list.Add(g);
                if (list.Count > 0) return list[rng.Next(list.Count)];
                r = Mathf.Max(minR, r - 1);
                if (tries == 2) r = 0;
            }
            return Db.GearList[0];
        }

        static CardDef PickWeighted(List<CardDef> pool, System.Random rng)
        {
            int total = 0;
            foreach (var c in pool) total += c.weight;
            int roll = rng.Next(Mathf.Max(1, total));
            foreach (var c in pool) { roll -= c.weight; if (roll < 0) return c; }
            return pool[pool.Count - 1];
        }

        public static void Shuffle<T>(List<T> l, System.Random rng)
        {
            for (int i = l.Count - 1; i > 0; i--) { int j = rng.Next(i + 1); var t = l[i]; l[i] = l[j]; l[j] = t; }
        }
    }
}
