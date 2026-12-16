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
        // achievements and records
        public List<string> feats = new List<string>();      // achievements earned
        public int kills, elites, events, legendaries;
        public List<string> bossesBeaten = new List<string>();
        public List<string> winsAs = new List<string>();     // heroes that have won
        public int maxFloor;
        public List<int> endlessBest = new List<int>();      // top floors reached in the Endless Abyss
        public List<string> dailyLog = new List<string>();   // "yyyymmdd hero floor souls"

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

        public bool CardAvailable(CardDef c)
        {
            if (Db.Unlocked.TryGetValue(c.id, out var from)) c = Db.Cards[from];
            return c.unlock == 0 || Has("card:" + c.id);
        }
        public bool HeroAvailable(HeroDef h) => h.unlock == 0 || Has("hero:" + h.id);
    }

    [Serializable]
    public class RunState
    {
        public string hero = "rogue";
        public int baseMaxHp, hp, baseAtk, baseDef, baseSpd;
        public int gold, xp, level = 1;
        public int floor = 1;
        public int ver = 2;                     // save format; older runs (3-slot gear) can't be loaded
        public string mode = "normal";          // normal (30 floors), endless (no bottom), daily (one seed a day)
        public int daily;                       // daily run: yyyymmdd
        public int shards;                      // from salvaging gear; reroll an item's extras
        public bool phoenixUsed;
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
        public List<Item> eq = new List<Item>();     // 8 slots, EqSlot order; empty Item = nothing worn
        public List<Item> bag = new List<Item>();
        public List<string> perks = new List<string>();
        public List<string> offer = new List<string>();   // card reward choices
        public List<Item> shopItems = new List<Item>();   // camp gear for sale (empty = sold)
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

        // ---------------------------------------------------------------- equipment
        public Item Worn(EqSlot s)
        {
            Fix();
            var it = eq[(int)s];
            return it.Empty ? null : it;
        }

        /// <summary>Makes sure the 8 slots exist (fresh runs, loaded runs).</summary>
        public void Fix()
        {
            if (eq == null) eq = new List<Item>();
            while (eq.Count < 9) eq.Add(new Item());
            if (bag == null) bag = new List<Item>();
            if (shopItems == null) shopItems = new List<Item>();
        }

        public bool HasFx(string fx)
        {
            Fix();
            foreach (var it in eq) if (!it.Empty && it.B.fx == fx) return true;
            return false;
        }

        public bool Owns(string baseId)
        {
            Fix();
            foreach (var it in eq) if (it.b == baseId) return true;
            foreach (var it in bag) if (it.b == baseId) return true;
            return false;
        }

        public int SetCount(string set)
        {
            Fix();
            int n = 0;
            foreach (var it in eq) if (!it.Empty && it.B.set == set) n++;
            return n;
        }

        /// <summary>Everything worn added up, plus set bonuses (recomputed on demand; 8 items is cheap).</summary>
        public Stats Gear
        {
            get
            {
                Fix();
                var t = new Stats();
                foreach (var it in eq) if (!it.Empty) t.Add(Items.StatsOf(it));
                if (SetCount("nightstalker") >= 2) t.crit += 10;
                if (SetCount("nightstalker") >= 4) t.dodge += 15;
                if (SetCount("bloodfury") >= 2) t.life += 10;
                if (SetCount("templar") >= 2) t.def += 3;
                if (SetCount("saint") >= 2) t.heal += 20;
                return t;
            }
        }

        public int PerkCount(string id) { int n = 0; foreach (var p in perks) if (p == id) n++; return n; }
        public bool HasPerk(string id) => perks.Contains(id);

        public int MaxHp => Mathf.Max(1, baseMaxHp + Gear.hp);
        public int Atk => Mathf.Max(1, baseAtk + Gear.atk);
        public int Def => Mathf.Max(0, baseDef + Gear.def);
        public int Spd => Mathf.Max(0, baseSpd + Gear.spd);
        public int Crit => Mathf.Clamp(Gear.crit, 0, 60);
        public int Dodge => Mathf.Clamp(Gear.dodge, 0, 40);
        public int Lifesteal => Mathf.Clamp(Gear.life, 0, 60);
        public int Thorns => Mathf.Max(0, Gear.thorns);
        public int VsUndead => Mathf.Max(0, Gear.undead);
        public int PoisonRes => HasFx("antivenom") ? 100 : Mathf.Clamp(Gear.pres, 0, 100);
        public int TrapRes => Mathf.Clamp(Gear.tres, 0, 80);
        public int HealBonus => Mathf.Max(0, Gear.heal);
        public float GoldMul => 1f + Gear.gold / 100f + 0.2f * PerkCount("greedy");
        public int XpNeed => 10 + 6 * (level - 1);
        /// <summary>1 Crypt, 2 Sewers, 3 Ice Caves (the Endless Abyss cycles through them).</summary>
        public int Act => (floor - 1) / GameInfo.FloorsPerAct % 3 + 1;
        /// <summary>Times the Endless Abyss has gone round all three acts (makes monsters tougher).</summary>
        public int Cycle => (floor - 1) / (GameInfo.FloorsPerAct * 3);
        public int ActFloor => (floor - 1) % GameInfo.FloorsPerAct + 1;
        public int MaxFloor => mode == "endless" ? 9999 : mode == "daily" ? Daily.Depth(daily, Daily.Floors) : GameInfo.Floors;
        /// <summary>The floor number players see (the Daily counts 1 to 5).</summary>
        public int ShownFloor => mode == "daily" ? Daily.Index(this) : floor;
        public int ShownMax => mode == "daily" ? Daily.Floors : GameInfo.Floors;
        public List<string> mods = new List<string>();      // daily modifiers
        public int partySize = 1;                            // co-op: heroes in the party (1 = solo)
        public bool BossFloor => ActFloor == 5 || ActFloor == 10;
        public string BossId
        {
            get
            {
                if (!BossFloor) return null;
                switch (Act) { case 2: return ActFloor == 5 ? "boss_mushking" : "boss_demon"; case 3: return ActFloor == 5 ? "boss_yeti" : "boss_dragon"; }
                return ActFloor == 5 ? "boss_warden" : "boss_lich";
            }
        }
        public int DangerTarget => 3 + ActFloor + 2 * (Act - 1) + (asc >= 10 ? 2 : 0);
        public int PackSize => packSize;
        public bool Asc(int level) => asc >= level;
        public int Price(int basePrice) => Asc(7) ? Mathf.RoundToInt(basePrice * 1.25f) : basePrice;

        public void ClampHp() { hp = Mathf.Clamp(hp, 0, MaxHp); }

        public static RunState New(HeroDef h, Meta meta, int seed = 0, string mode = "normal")
        {
            if (mode == "daily") { meta = new Meta(); if (seed == 0) seed = Feats.Today; }   // the day's seed for everyone, no Sanctum bonuses
            while (meta.sanctum.Count < Db.Sanctum.Count) meta.sanctum.Add(0);
            int asc = mode == "daily" ? 0 : Mathf.Clamp(meta.asc, 0, meta.MaxAscension);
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
            r.mode = mode;

            r.Fix();
            var rng0 = new System.Random(r.seed);
            var start = Items.StartGear(h.id);
            for (int i = 0; i < 9; i++)
                if (!string.IsNullOrEmpty(start[i]) && Items.Base(start[i]) != null) r.eq[i] = Items.Make(Items.Base(start[i]), Rarity.Common, 1, rng0);
            r.deck.AddRange(h.deck);
            if (asc >= 2) r.deck.Add("haunted_corridor");
            if (asc >= 8) r.deck.Add("cursed_idol");
            r.hp = r.MaxHp;
            if (mode == "daily") Daily.Setup(r, seed);
            return r;
        }

        const string Key = "dd_run_v1";
        public static bool Exists => PlayerPrefs.HasKey(Key);
        public static RunState Load()
        {
            try
            {
                var r = JsonUtility.FromJson<RunState>(PlayerPrefs.GetString(Key, ""));
                if (r != null && r.ver == 2 && r.deck != null && r.deck.Count > 0) { r.Fix(); return r; }
            }
            catch (Exception e) { Debug.LogWarning("[DungeonDraft] run load failed: " + e.Message); }
            return null;
        }
        public void Save() { if (mode == "coop") return; PlayerPrefs.SetString(Key, JsonUtility.ToJson(this)); PlayerPrefs.Save(); }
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

        /// <summary>Puts found gear into the backpack. When the pack is full it's salvaged into shards instead.</summary>
        public bool Stash(Item it)
        {
            Fix();
            if (bag.Count < PackSize) { bag.Add(it); return true; }
            shards += Items.Shards(it);
            return false;
        }

        /// <summary>Where a backpack item would go: the empty matching slot, else the first matching one.</summary>
        public EqSlot BestSlot(Item it)
        {
            var slots = Items.SlotsFor(it.B, hero);
            foreach (var s in slots) if (Worn(s) == null) return s;
            return slots[0];
        }

        public bool CanWear(Item it) => it != null && !it.Empty && Items.CanUse(it.B, hero);

        public void Equip(int bagIndex, EqSlot slot)
        {
            Fix();
            if (bagIndex < 0 || bagIndex >= bag.Count) return;
            var it = bag[bagIndex];
            if (!CanWear(it) || Array.IndexOf(Items.SlotsFor(it.B, hero), slot) < 0) return;
            if (!CanEquip(it, slot)) return;
            var old = eq[(int)slot];
            eq[(int)slot] = it;
            bag.RemoveAt(bagIndex);
            if (!old.Empty) bag.Insert(Mathf.Min(bagIndex, bag.Count), old);
            // a two-hander frees the off hand; an off-hand item frees a two-hander
            var other = TwoHandConflict(it, slot);
            if (other.HasValue && !eq[(int)other.Value].Empty) { bag.Add(eq[(int)other.Value]); eq[(int)other.Value] = new Item(); }
            ClampHp();
        }

        /// <summary>The other hand that has to be emptied when this item goes in, if any.</summary>
        public EqSlot? TwoHandConflict(Item it, EqSlot slot)
        {
            Fix();
            if (Items.TwoHanded(it.B) && slot == EqSlot.Main) return EqSlot.Off;
            if (slot == EqSlot.Off && !eq[(int)EqSlot.Main].Empty && Items.TwoHanded(eq[(int)EqSlot.Main].B)) return EqSlot.Main;
            return null;
        }

        /// <summary>Equipping may push a second item into the backpack (two-handers); there must be room for it.</summary>
        public bool CanEquip(Item it, EqSlot slot)
        {
            var other = TwoHandConflict(it, slot);
            if (!other.HasValue || eq[(int)other.Value].Empty) return true;
            // the swapped-out item takes the new item's bag place; the second one needs a free slot
            return bag.Count <= PackSize - 1 + (eq[(int)slot].Empty ? 1 : 0);
        }

        public void Unequip(EqSlot s)
        {
            Fix();
            var old = eq[(int)s];
            if (old.Empty || bag.Count >= PackSize) return;
            eq[(int)s] = new Item();
            bag.Add(old);
            ClampHp();
        }

        public void Salvage(int i)
        {
            Fix();
            if (i < 0 || i >= bag.Count) return;
            shards += Items.Shards(bag[i]);
            bag.RemoveAt(i);
        }

        /// <summary>Blacksmith at camp: +1 level for gold.</summary>
        public bool Upgrade(Item it)
        {
            if (it == null || it.Empty || it.up >= Items.MaxUpgrade) return false;
            int cost = Price(Items.UpgradeCost(it));
            if (gold < cost) return false;
            gold -= cost;
            it.up++;
            ClampHp();
            return true;
        }

        /// <summary>Spend shards to reroll one of an item's random extras.</summary>
        public bool Reroll(Item it, int axIndex)
        {
            if (it == null || it.Empty || axIndex < 0 || axIndex >= it.ax.Count) return false;
            int cost = Items.RerollCost(it);
            if (shards < cost) return false;
            shards -= cost;
            string old = it.ax[axIndex];
            string key = old.Substring(0, old.IndexOf(':'));
            it.ax.RemoveAt(axIndex);
            it.ax.Insert(axIndex, Items.RollAffix(it, new System.Random(seed + floor * 977 + shards * 31 + it.lv), key));
            ClampHp();
            return true;
        }

        public System.Random Rng(int salt) => new System.Random(seed * 31 + floor * 7919 + salt);

        // ---------- Floor setup ----------
        public void DrawHand(Meta meta)
        {
            var rng = Rng(1);
            var pool = new List<string>(deck);
            Shuffle(pool, rng);
            hand.Clear();
            // co-op: the shared grid has 9 spaces, so each player holds fewer cards
            int baseHand = partySize > 1 ? Mathf.Max(3, Mathf.CeilToInt(8f / partySize)) : GameInfo.HandSize;
            int n = baseHand + handBonus + extraDraw;
            extraDraw = 0;
            for (int i = 0; i < pool.Count && hand.Count < n; i++) hand.Add(pool[i]);
            placed.Clear();
            // a hand needs enough rooms to reach the exit (3 in a straight line)
            phase = "build";
        }

        /// <summary>Curses join the deck as the dungeon gets deeper.</summary>
        public string CurseForFloor()
        {
            switch (ActFloor)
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
            foreach (var c in Db.CardList) if (c.weight > 0 && (c.act == 0 || c.act == Act) && meta.CardAvailable(c)) pool.Add(c);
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
            shopCards.Clear();
            removedCard = false;
            boughtCard = false;
            shopItems.Clear();
            for (int i = 0; i < 2 + (traderSlots >= 1 ? 1 : 0); i++)
                shopItems.Add(Items.Roll(this, meta, rng, floor >= 6 ? 1 : 0, 3));
            var pool = new List<CardDef>();
            foreach (var c in Db.CardList) if (c.weight > 0 && (c.act == 0 || c.act == Act) && meta.CardAvailable(c)) pool.Add(c);
            for (int k = 0; k < 2 + (traderSlots >= 2 ? 1 : 0) && pool.Count > 0; k++)
            {
                var c = PickWeighted(pool, rng);
                shopCards.Add(c.id);
                pool.Remove(c);
            }
        }

        public int CardPrice(CardDef c) => Price(c.type == CardType.Monster ? 12 : 18);
        public int GearPrice(Item it) => Price(Items.Price(it));
        public int RemovePrice => Price(15);
        public int HealPrice => Mathf.Max(2, restBase) * Act * (Asc(3) ? 2 : 1);

        /// <summary>A new act turns the deck's monster rooms into that act's monsters. Returns how many changed.</summary>
        public int EnterAct(int act)
        {
            int n = 0;
            for (int i = 0; i < deck.Count; i++)
            {
                var to = Db.ForAct(deck[i], act);
                if (to != deck[i]) { deck[i] = to; n++; }
            }
            return n;
        }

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
