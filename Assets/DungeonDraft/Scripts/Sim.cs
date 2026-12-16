using System.Collections.Generic;
using UnityEngine;

namespace DungeonDraft
{
    public enum EvKind
    {
        Move,        // hero walks into cell
        FightStart,  // enemies listed in names
        HeroHit,     // hero strikes enemy idx for a
        EnemyHit,    // enemy idx strikes hero for a
        AllyHit,     // skeleton ally / thorns / drain strikes enemy idx for a (s = what)
        EnemyDie,    // enemy idx dies
        EnemyHeal,   // enemy idx heals a
        Summon,      // a skeleton joins at idx 0
        FightWon,
        HeroDie,
        Revive,      // Second Chance: back at a HP
        Hurt,        // trap / poison / curse damage a, text s
        Heal,        // heal a
        Gold,        // +a gold (negative = paid)
        Gear,        // found gear s (b = 1 if stashed, 0 if sold)
        Xp,          // +a xp
        LevelUp,
        Buff,        // text s
        Text,        // floating text s
        Exit,
        Dodge,       // the hero dodges enemy idx
        Phase,       // boss idx enters its second phase (s = what changes)
    }

    [System.Serializable]
    public class Ev
    {
        public EvKind kind;
        public Vector2Int cell;
        public int a, b, idx;
        public string s;
        public int heroHp, heroMax;
        public List<string> names;   // FightStart: enemy names
        public List<int> hps;        // FightStart: enemy hp
        public List<int> arts;       // FightStart: enemy art ids
        public List<Color> skins;
        public Item item;            // Gear: what was found
        public List<int> elites;     // FightStart: 1 for elite monsters
        public int hero;             // which hero of the party this is about (0 when playing alone)
    }

    public class FloorResult
    {
        public bool died, victory;
        public int gold, xp, souls, over;
        public int goldBefore;
        public List<Item> found = new List<Item>();
        public int elitesKilled, events, legendaries;
        public List<string> bosses = new List<string>();
        public string killer;
    }

    /// <summary>Plays one floor out in logic: walks the route, resolves every room and fight, and records events for the show.</summary>
    public class Sim
    {
        class Foe
        {
            public MonsterDef def;
            public string name;
            public int hp, max, atk, def_, spd;
            public bool undead;
            public int art;
            public Color skin;
            public string[] traits;     // elite traits (null = ordinary)
            public int shieldHits, attacks, summonEvery, drainMul = 1;
            public bool phase2, exploded;
            public float atkMul = 1f;
            public int regen;
            public bool Has(string t) => traits != null && System.Array.IndexOf(traits, t) >= 0;
        }

        RunState run;                // the hero acting right now (switched by Use in a party)
        readonly List<RunState> party;
        int cur;
        class Ctx { public int atkBuff, defBuff, spdBuff, rage, blocks, manaShield; public float vampCarry; public bool firstBlow, backstab, dead; }
        readonly Ctx[] ctx;
        int lootTurn;
        readonly Board board;
        readonly Meta meta;
        readonly System.Random rng;
        readonly List<Combo> combos;
        public readonly List<Ev> events = new List<Ev>();
        public readonly FloorResult result = new FloorResult();

        int atkBuff, defBuff, spdBuff;
        bool skipNext;
        Vector2Int at;
        float vampCarry;

        public Sim(RunState run, Board board, Meta meta) : this(new List<RunState> { run }, board, meta) { }

        /// <summary>A party of 1 to 4 heroes walking the same floor together (co-op). Index 0 sets the shared dice.</summary>
        public Sim(List<RunState> party, Board board, Meta meta)
        {
            this.party = party;
            run = party[0];
            this.board = board;
            this.meta = meta;
            rng = run.Rng(5);
            combos = board.Combos();
            ctx = new Ctx[party.Count];
            for (int k = 0; k < party.Count; k++) ctx[k] = new Ctx { dead = party[k].hp <= 0 };
            lootTurn = run.floor % party.Count;
        }

        int N => party.Count;
        bool Alive(int k) => !ctx[k].dead && party[k].hp > 0;
        bool AnyAlive() { for (int k = 0; k < N; k++) if (Alive(k)) return true; return false; }

        /// <summary>Switches the acting hero (saves the per-hero fight state of the last one).</summary>
        void Use(int k)
        {
            if (k == cur) return;
            var c = ctx[cur];
            c.atkBuff = atkBuff; c.defBuff = defBuff; c.spdBuff = spdBuff; c.rage = rage; c.blocks = blocks; c.manaShield = manaShield;
            c.vampCarry = vampCarry; c.firstBlow = firstBlow; c.backstab = backstab;
            cur = k; run = party[k];
            c = ctx[k];
            atkBuff = c.atkBuff; defBuff = c.defBuff; spdBuff = c.spdBuff; rage = c.rage; blocks = c.blocks; manaShield = c.manaShield;
            vampCarry = c.vampCarry; firstBlow = c.firstBlow; backstab = c.backstab;
        }

        /// <summary>Runs an action for every living hero in turn.</summary>
        void Each(System.Action a)
        {
            for (int k = 0; k < N; k++) if (Alive(k)) { Use(k); a(); }
            if (Alive(0)) Use(0);
        }

        int Atk => Mathf.Max(1, run.Atk + atkBuff);
        int Def => Mathf.Max(0, run.Def + defBuff);
        int Spd => Mathf.Max(0, run.Spd + spdBuff);

        Ev E(EvKind k, int a = 0, string s = null)
        {
            var e = new Ev { kind = k, cell = at, a = a, s = s, heroHp = run.hp, heroMax = run.MaxHp, hero = cur };
            events.Add(e);
            return e;
        }

        void Gold(int amount, string why = null)
        {
            if (amount > 0) amount = Mathf.Max(1, Mathf.RoundToInt(amount * run.GoldMul * (Daily.Has(run, "poor") ? 0.5f : 1f)));
            run.gold = Mathf.Max(0, run.gold + amount);
            result.gold += amount;
            E(EvKind.Gold, amount, why);
        }

        void Heal(int amount, bool full = false)
        {
            if (!full && amount > 0) amount = Mathf.RoundToInt(amount * (1f + run.HealBonus / 100f));
            int before = run.hp;
            run.hp = Mathf.Min(run.MaxHp, run.hp + amount);
            if (run.hp > before) E(EvKind.Heal, run.hp - before);
        }

        bool Hurt(int amount, string why)
        {
            if (amount <= 0) return false;
            run.hp -= amount;
            E(EvKind.Hurt, amount, why);
            if (run.hp <= 0) return Dies(why);
            return false;
        }

        void Xp(int amount)
        {
            result.xp += amount;
            E(EvKind.Xp, amount);
            int lv = run.AddXp(amount);
            for (int i = 0; i < lv; i++) E(EvKind.LevelUp, run.level);
        }

        /// <summary>The hero drops to 0 HP. Second Chance (Sanctum) brings them back once per run.</summary>
        bool Dies(string killer)
        {
            if (run.HasFx("phoenix") && !run.phoenixUsed)
            {
                run.phoenixUsed = true;
                run.hp = Mathf.Max(1, Mathf.CeilToInt(run.MaxHp * 0.3f));
                E(EvKind.Revive, run.hp, "Phoenix Feather!");
                return false;
            }
            if (run.revives > 0)
            {
                run.revives--;
                run.hp = Mathf.Max(1, Mathf.CeilToInt(run.MaxHp * 0.3f));
                E(EvKind.Revive, run.hp, "Second Chance!");
                return false;
            }
            run.hp = 0;
            ctx[cur].dead = true;
            E(EvKind.HeroDie);
            if (AnyAlive()) return false;      // the rest of the party fights on
            result.died = true;
            result.killer = killer;
            return true;
        }

        int TrapDamage(int d)
        {
            if (run.HasPerk("nimble")) d = Mathf.Max(1, d / 2);
            return Mathf.Max(1, Mathf.RoundToInt(d * (1f - run.TrapRes / 100f)));
        }

        /// <summary>Poison sticks unless resisted (resistance is a percent chance).</summary>
        bool Poisoned()
        {
            if (run.PoisonRes >= 100) return false;
            return rng.Next(100) >= run.PoisonRes;
        }

        /// <summary>Curses work on the whole floor wherever they were placed (so they can't be tucked away).</summary>
        void FloorCurses()
        {
            foreach (var p in board.Cells())
            {
                var c = board.Card(p);
                if (c == null || c.type != CardType.Curse) continue;
                at = p;
                switch (c.id)
                {
                    case "haunted_corridor": defBuff -= 1; E(EvKind.Buff, -1, "Haunted: -1 DEF"); break;
                    case "cursed_idol":
                        if (run.gold >= 5) Gold(-5, "The idol's whisper");
                        else Hurt(3, "Cursed Idol");
                        break;
                    case "darkness": E(EvKind.Text, 0, "Darkness falls"); break;
                }
            }
            at = GameInfo.Entrance;
        }

        public void Run(List<Vector2Int> route)
        {
            result.goldBefore = run.gold;
            var done = new HashSet<Vector2Int> { GameInfo.Entrance };
            at = GameInfo.Entrance;
            Each(FloorCurses);

            for (int i = 1; i < route.Count && !result.died; i++)
            {
                at = route[i];
                E(EvKind.Move);
                if (done.Contains(at)) continue;
                done.Add(at);

                bool wiped = false;
                Each(() =>
                {
                    if (run.PoisonRes >= 100) run.poison = 0;
                    if (run.poison > 0)
                    {
                        run.poison--;
                        if (Hurt(1, "Poison")) wiped = true;
                    }
                });
                if (wiped || result.died) break;

                if (at == GameInfo.Exit)
                {
                    if (board.boss != null)
                    {
                        var boss = Db.Cards[board.boss];
                        if (!Fight(new List<CardDef> { boss }, boss.name)) break;
                        result.souls += board.boss == "boss_lich" ? 10 : 5;
                    }
                    E(EvKind.Exit);
                    break;
                }

                if (skipNext)
                {
                    skipNext = false;
                    E(EvKind.Text, 0, "Fell past it!");
                    continue;
                }

                var card = board.Card(at);
                if (card == null) continue;
                Room(card, done);
            }

            if (!result.died)
            {
                // danger bonus
                int over = board.Danger - run.DangerTarget;
                if (over > 0)
                {
                    result.over = over;
                    for (int k = 0; k < N; k++) party[k].gold += over * 4;
                    result.gold += over * 4;
                    result.souls += over;
                }
                result.souls += 1 + (run.ActFloor - 1) / 2 + (run.Act - 1) * 2 + run.Cycle * 3;
                if (run.floor >= run.MaxFloor) { result.victory = true; result.souls += 30; }
            }
            int baseSouls = result.souls;
            for (int k = 0; k < N; k++) party[k].souls += Mathf.RoundToInt(baseSouls * party[k].soulMul);
            result.souls = Mathf.RoundToInt(baseSouls * party[0].soulMul);
        }

        void Room(CardDef card, HashSet<Vector2Int> done)
        {
            switch (card.type)
            {
                case CardType.Monster:
                {
                    var foes = new List<CardDef> { card };
                    bool nest = false;
                    var partner = board.NestPartner(combos, at);
                    if (Board.Inside(partner) && !done.Contains(partner))
                    {
                        foes.Add(board.Card(partner));
                        done.Add(partner);
                        nest = true;
                        E(EvKind.Text, 0, "Nest!");
                    }
                    if (card.mon.mimic && !run.HasFx("lantern")) E(EvKind.Text, 0, "It's a Mimic!");
                    Fight(foes, card.name, nest, Elites.Roll(party[0], at));
                    break;
                }
                case CardType.Treasure: Each(() => Treasure(card)); break;
                case CardType.Support: Each(() => Support(card)); break;
                case CardType.Trap: Each(() => Trap(card)); break;
                case CardType.Curse: Each(() => Curse(card)); break;
                case CardType.Event: Each(() => Event(card)); break;
            }
        }

        /// <summary>Event rooms: the hero decides by personality.</summary>
        void Event(CardDef c)
        {
            var p = run.H.pers;
            bool bold = p == Personality.Greedy || p == Personality.Reckless || p == Personality.Curious;
            result.events++;
            switch (c.id)
            {
                case "gambler":
                    if (!bold) { E(EvKind.Text, 0, "Walks past the gambler"); break; }
                    if (run.gold < 10) { E(EvKind.Text, 0, "Can't afford the bet"); break; }
                    Gold(-10, "A 10 gold bet");
                    if (rng.NextDouble() < 0.5) Gold(25, "Won the bet!");
                    else E(EvKind.Text, 0, "Lost the bet");
                    break;
                case "wishing_well":
                    if (run.gold < 5) { E(EvKind.Text, 0, "No coins to wish with"); break; }
                    Gold(-5, "A coin for the well");
                    switch (rng.Next(3))
                    {
                        case 0: atkBuff += 2; E(EvKind.Buff, 2, "Wish: +2 ATK"); break;
                        case 1: Heal(Mathf.CeilToInt(run.MaxHp * 0.25f)); break;
                        default: run.baseMaxHp += 3; run.hp += 3; E(EvKind.Buff, 3, "Wish: +3 Max HP"); break;
                    }
                    break;
                case "cursed_chest":
                {
                    if (!bold) { E(EvKind.Text, 0, "Leaves the cursed chest alone"); break; }
                    Found(Items.Roll(run, meta, rng, 2, 4));
                    string[] curses = { "haunted_corridor", "cursed_idol", "darkness" };
                    var cu = curses[rng.Next(curses.Length)];
                    run.deck.Add(cu);
                    E(EvKind.Text, 0, "Cursed: " + Db.Cards[cu].name + " joins your deck");
                    break;
                }
                case "ambush":
                {
                    E(EvKind.Text, 0, "Ambush!");
                    var m = Db.Cards[Db.ForAct("goblin_den", run.Act)];
                    if (!Fight(new List<CardDef> { m, m }, "Ambush")) return;
                    Found(Items.Roll(run, meta, rng, 1, 3));
                    break;
                }
                case "blood_altar":
                    if (p != Personality.Reckless && p != Personality.Curious) { E(EvKind.Text, 0, "Refuses the blood altar"); break; }
                    run.baseMaxHp = Mathf.Max(5, run.baseMaxHp - 4);
                    run.baseAtk += 1;
                    run.ClampHp();
                    E(EvKind.Buff, 1, "Blood pact: +1 ATK, -4 Max HP");
                    break;
                case "lost_adventurer":
                    if (p == Personality.Greedy) { Gold(10, "Robbed the adventurer"); break; }
                    if (p == Personality.Reckless) { E(EvKind.Text, 0, "Ignores the adventurer"); break; }
                    if (run.gold < 5) { E(EvKind.Text, 0, "Nothing to give him"); break; }
                    Gold(-5, "Helped the adventurer");
                    Found(Items.Roll(run, meta, rng, 1, 3));
                    break;
            }
        }

        void Treasure(CardDef c)
        {
            bool pick = run.HasFx("lockpick");
            switch (c.id)
            {
                case "coin_cache": Gold(8); break;
                case "vault":
                    if (pick) E(EvKind.Text, 0, "Lockpicked!");
                    else if (Hurt(TrapDamage(3), "Vault trap")) return;
                    Gold(20);
                    break;
                case "armory":
                {
                    bool blessed = board.HasCombo(combos, at, ComboKind.Blessed);
                    Found(Items.Roll(run, meta, rng, blessed ? 2 : 0, blessed ? 3 : 2));
                    break;
                }
                case "relic_altar":
                {
                    if (!pick) { run.baseMaxHp = Mathf.Max(5, run.baseMaxHp - 5); run.ClampHp(); E(EvKind.Text, 0, "-5 Max HP"); }
                    else E(EvKind.Text, 0, "Lockpicked!");
                    // deeper altars sometimes hold a piece of the Lich Lord's regalia
                    if (run.floor >= 4 && rng.NextDouble() < 0.25) Found(Items.RollSet(run, rng));
                    else Found(Items.Roll(run, meta, rng, 2, 4));
                    break;
                }
                case "gem_vein":
                {
                    int n = board.CountAround(at, x => x.IsMonster);
                    Gold(2 + 3 * n);
                    break;
                }
            }
        }

        void Found(Item it)
        {
            if (N > 1)
            {
                // loot goes round the party
                for (int t = 0; t < N; t++) { int k = (lootTurn + t) % N; if (Alive(k)) { Use(k); lootTurn = k + 1; break; } }
            }
            bool kept = run.Stash(it);
            result.found.Add(it);
            if (it.R == Rarity.Legendary) result.legendaries++;
            var e = E(EvKind.Gear, kept ? 0 : Items.Shards(it), Items.Name(it));
            e.item = it;
            e.b = kept ? 1 : 0;
        }

        void Support(CardDef c)
        {
            switch (c.id)
            {
                case "campfire":
                    if (board.HasCombo(combos, at, ComboKind.Bonfire)) Heal(run.MaxHp, true);
                    else Heal(Mathf.CeilToInt(run.MaxHp * (run.HasPerk("medic") ? 0.35f : 0.2f)));
                    break;
                case "shrine": atkBuff += 2; E(EvKind.Buff, 2, "+2 ATK"); break;
                case "library": run.extraDraw += 2; E(EvKind.Buff, 0, "+2 cards next floor"); break;
                case "fountain":
                    Heal(run.MaxHp, true);
                    run.deck.Remove("fountain");
                    E(EvKind.Text, 0, "The fountain runs dry");
                    break;
                case "blacksmith":
                {
                    // the forge upgrades the main-hand weapon (or the off hand if that's better to improve)
                    var w = run.Worn(EqSlot.Main) ?? run.Worn(EqSlot.Off);
                    if (w != null && w.up < Items.MaxUpgrade) { w.up++; E(EvKind.Buff, 1, Items.Name(w)); }
                    else { atkBuff += 2; E(EvKind.Buff, 2, "+2 ATK"); }
                    break;
                }
                case "merchant":
                {
                    int bought = 0;
                    while (bought < 3 && run.gold >= 6 && run.hp <= run.MaxHp - 5)
                    {
                        run.gold -= 6; result.gold -= 6;
                        E(EvKind.Gold, -6, "Potion");
                        Heal(8);
                        bought++;
                    }
                    if (bought == 0) E(EvKind.Text, 0, "Nothing to buy");
                    break;
                }
            }
        }

        void Trap(CardDef c)
        {
            bool boots = run.HasFx("feather");
            switch (c.id)
            {
                case "spike_hall": Hurt(TrapDamage(4), "Spikes"); break;
                case "collapsing_bridge":
                    if (boots) { E(EvKind.Text, 0, "Light on your feet"); spdBuff += 1; }
                    else if (rng.NextDouble() < 0.5) Hurt(TrapDamage(6), "The bridge collapsed");
                    else { spdBuff += 1; E(EvKind.Buff, 1, "+1 SPD"); }
                    break;
                case "gas_vent":
                    if (!Poisoned()) E(EvKind.Text, 0, "Resisted the poison");
                    else { run.poison = Mathf.Max(run.poison, 3); E(EvKind.Text, 0, "Poisoned!"); }
                    break;
                case "pit":
                    if (boots) E(EvKind.Text, 0, "Hopped over the pit");
                    else if (!Hurt(TrapDamage(3), "Pit")) skipNext = true;
                    break;
            }
        }

        void Curse(CardDef c)
        {
            switch (c.id)
            {
                // walking through a curse doubles its floor-wide effect
                case "haunted_corridor": defBuff -= 1; E(EvKind.Buff, -1, "-1 more DEF"); break;
                case "cursed_idol":
                    if (run.gold >= 5) Gold(-5, "The idol takes its due");
                    else Hurt(3, "Cursed Idol");
                    break;
                case "darkness": spdBuff -= 2; E(EvKind.Buff, -2, "Lost in the dark: -2 SPD"); break;
            }
        }

        Foe MakeFoe(MonsterDef m, bool scale)
        {
            int f = run.floor - 1 + (run.mode == "daily" ? Daily.Extra : 0);
            float hpScale = scale ? 1f + HpK * f + HpK2 * f * f : 1f;
            if (Daily.Has(run, "giants")) hpScale *= 1.4f;
            hpScale *= 1f + 0.5f * run.Cycle;     // each lap of the Endless Abyss
            var foe = new Foe
            {
                def = m, name = m.name,
                // monsters keep pace with the gear the hero finds (item level follows the floor)
                max = Mathf.RoundToInt(m.hp * hpScale),
                atk = m.atk + (scale ? (m.count > 1 ? Mathf.RoundToInt(f * AtkK * 0.6f) : Mathf.RoundToInt(f * AtkK)) : 0) + run.Cycle * 4,
                def_ = m.def + (scale ? Mathf.RoundToInt(f * DefK) : 0),
                spd = m.spd, undead = m.undead, art = m.art, skin = m.skin,
                summonEvery = m.summonEvery, regen = m.regen,
            };
            bool boss = m.bossKind != null;
            float hpMul = 1f + (run.Asc(1) ? 0.1f : 0f) + (run.Asc(9) ? 0.15f : 0f) + (boss && run.Asc(5) ? 0.25f : 0f);
            if (boss)
            {
                // the first boss is a gentle wall; each later one hits harder
                int bi = Mathf.Max(0, (run.floor - 1) / 5);          // 0 on floor 5, 5 on floor 30
                foe.max = Mathf.RoundToInt(foe.max * (BossHp + 0.15f * bi));
                foe.atk += Mathf.RoundToInt(BossAtk * (run.Act - 1)) + bi / 2;
                if (run.mode == "daily") { foe.max = Mathf.RoundToInt(foe.max * Daily.BossHp); foe.atk = Mathf.RoundToInt(foe.atk * Daily.BossAtk); }
            }
            foe.max = Mathf.Max(1, Mathf.RoundToInt(foe.max * hpMul));
            if (run.Asc(4)) foe.atk += 1;
            if (Daily.Has(run, "thick")) foe.def_ += 2;
            if (Daily.Has(run, "blood")) foe.atk = Mathf.CeilToInt(foe.atk * 1.25f);
            if (boss && run.Asc(10)) foe.atk += 1;
            foe.hp = foe.max;
            return foe;
        }

        void MakeElite(Foe fo, string[] traits)
        {
            int f = run.floor - 1;
            fo.traits = traits;
            fo.name = string.Join(" ", traits) + " " + fo.name;
            fo.max = Mathf.RoundToInt(fo.max * EliteHp);
            fo.hp = fo.max;
            fo.atk += 1 + f / 6;
            if (fo.Has("Armored")) fo.def_ += 2 + f / 5;
            if (fo.Has("Shielded")) fo.shieldHits = 1;
            if (fo.Has("Summoner")) fo.summonEvery = 3;
        }

        /// <summary>Armour soaks damage, but at least 30% of a hit always gets through (stacked DEF can't make you immune).</summary>
        public static int Hit(int atk, int def) => Mathf.Max(1, Mathf.Max(atk - def, Mathf.CeilToInt(atk * ArmourFloor)));
        public static float ArmourFloor = 0.3f;

        public static float CoopMobHp = 0.7f, CoopMobAtk = 0.7f, CoopBossHp = 0.65f;
        public static float HpK = 0.3f, HpK2 = 0.016f, AtkK = 1.1f, DefK = 0.3f, BossHp = 0.85f, BossAtk = 2f, EliteHp = 1.6f;

        /// <summary>Returns true if the hero survives.</summary>
        bool Fight(List<CardDef> rooms, string title, bool nest = false, string[] elite = null)
        {
            var foes = new List<Foe>();
            int xp = 0, gold = 0;
            bool gearDrop = false;
            foreach (var room in rooms)
            {
                int count = room.type == CardType.Boss ? room.mon.count : Mathf.Min(room.mon.count * N, Mathf.Max(room.mon.count, 6));
                for (int k = 0; k < count; k++)
                {
                    var fo = MakeFoe(room.mon, true);
                    if (N > 1 && room.type == CardType.Boss) { fo.max = Mathf.RoundToInt(fo.max * CoopBossHp * N); fo.hp = fo.max; }
                    else if (N > 1) { fo.max = Mathf.Max(1, Mathf.RoundToInt(fo.max * CoopMobHp)); fo.hp = fo.max; fo.atk = Mathf.Max(1, Mathf.RoundToInt(fo.atk * CoopMobAtk)); }
                    if (k == 0 && room == rooms[0] && elite != null && room.type != CardType.Boss) { MakeElite(fo, elite); gearDrop = true; xp += room.mon.xp; gold += room.mon.gold; }
                    foes.Add(fo);
                }
                xp += room.mon.xp * count;
                gold += room.mon.gold * count;
                gearDrop |= room.mon.dropsGear;
            }
            if (nest) { xp = Mathf.RoundToInt(xp * 1.5f); gold = Mathf.RoundToInt(gold * 1.5f); }
            // a little extra per floor, so deep fights stay worth it
            xp += run.floor - 1;

            // combos that act before the fight
            bool spikes = board.HasCombo(combos, at, ComboKind.Spikes);
            bool gas = board.HasCombo(combos, at, ComboKind.Gas);
            foreach (var fo in foes)
            {
                if (spikes && fo.def.summonEvery == 0) fo.hp = Mathf.Max(1, fo.hp - 6);
                if (gas && fo.def.summonEvery == 0) fo.hp = Mathf.Max(1, fo.hp / 2);
            }

            var start = E(EvKind.FightStart, 0, title);
            start.names = new List<string>();
            start.hps = new List<int>();
            start.arts = new List<int>();
            start.skins = new List<Color>();
            start.elites = new List<int>();
            foreach (var fo in foes) { start.names.Add(fo.name); start.hps.Add(fo.hp); start.arts.Add(fo.art); start.skins.Add(fo.skin); start.elites.Add(fo.traits != null ? 1 : 0); }
            int spdBefore = spdBuff;
            foreach (var fo in foes)
                if (fo.def.bossKind == "frost") { spdBuff -= 2; E(EvKind.Text, 0, "Frozen: -2 SPD"); }
            if (spikes) E(EvKind.Text, 0, "Spiked!");
            if (gas) E(EvKind.Text, 0, "Weakened by gas");

            if (board.HasCombo(combos, at, ComboKind.Scroll) && foes.Count > 0)
            {
                E(EvKind.Text, 0, "Spell scroll!");
                Strike(foes, 0, 10, EvKind.HeroHit);
            }

            Each(() =>
            {
                firstBlow = run.HasFx("firstblow");
                rage = 0;
                if (run.HasFx("dawn")) Heal(4);
                // class passives that act at the start of a fight
                backstab = run.hero == "rogue";
                var off = run.Worn(EqSlot.Off);
                blocks = run.hero == "paladin" && off != null && off.B.slot == ItemSlot.Shield ? (run.SetCount("templar") >= 4 ? 2 : 1) : 0;
                manaShield = 0;
                if (run.hero == "wizard")
                {
                    float k = 0.22f * (run.SetCount("archmage") >= 2 ? 1.5f : 1f) * (run.HasFx("bigshield") ? 2f : 1f);
                    manaShield = Mathf.Max(1, Mathf.RoundToInt(run.MaxHp * k));
                    E(EvKind.Text, manaShield, "Mana Shield " + manaShield);
                }
            });
            int maxSpd = 0;
            foreach (var fo in foes) maxSpd = Mathf.Max(maxSpd, fo.spd);

            for (int round = 1; round <= 80; round++)
            {
                if (AllDead(foes)) break;
                // quick heroes strike before the monsters, slow ones after
                for (int k = 0; k < N && !AllDead(foes); k++)
                {
                    if (!Alive(k)) continue;
                    Use(k);
                    if (Spd < maxSpd) continue;
                    HeroTurn(foes, round, run.HasFx("ally"));
                    if (Blast()) return false;
                }
                if (AllDead(foes)) break;
                if (N > 1 && round % 3 == 0 && Duo(foes)) { }
                if (AllDead(foes)) break;
                if (FoesTurn(foes, round)) return false;
                for (int k = 0; k < N && !AllDead(foes); k++)
                {
                    if (!Alive(k)) continue;
                    Use(k);
                    if (Spd >= maxSpd) continue;
                    HeroTurn(foes, round, run.HasFx("ally"));
                    if (Blast()) return false;
                }
            }
            if (AnyAlive()) for (int k = N - 1; k >= 0; k--) if (Alive(k)) Use(k);
            spdBuff = spdBefore;
            if (!AllDead(foes))
            {
                // stalemate guard: the hero wins a very long fight by exhaustion of the monsters
                foreach (var fo in foes) if (fo.hp > 0) { fo.hp = 0; E(EvKind.EnemyDie).idx = foes.IndexOf(fo); }
            }

            foreach (var fo in foes) if (fo.traits != null) result.elitesKilled++;
            foreach (var room in rooms) if (room.type == CardType.Boss) result.bosses.Add(room.id);
            E(EvKind.FightWon, 0, title);
            // every living hero gets an equal share (a party fights N times the monsters)
            int share = Mathf.Max(1, N);
            Each(() =>
            {
                run.kills += foes.Count;
                Gold(Mathf.Max(1, gold / share));
                Xp(Mathf.Max(1, xp / share));
            });
            if (gearDrop)
            {
                bool boss = rooms[0].type == CardType.Boss;
                if (boss)
                {
                    // the Warden's hoard: a piece of his set and a magic-or-better item
                    Found(Items.RollSet(run, rng));
                    Found(Items.Roll(run, meta, rng, 1, 4));
                }
                else Found(Items.Roll(run, meta, rng, 1, 4));
            }
            Each(() =>
            {
                if (run.HasFx("bloodstone")) Heal(2);
                if (run.hero == "cleric") { E(EvKind.Text, 0, "Blessing"); Heal(Mathf.Max(1, Mathf.RoundToInt(run.MaxHp * (run.SetCount("saint") >= 4 ? 0.25f : 0.1f)))); }
                if (run.HasPerk("second_wind")) Heal(4);
            });
            return true;
        }

        static bool AllDead(List<Foe> foes) { foreach (var f in foes) if (f.hp > 0) return false; return true; }

        bool firstBlow, backstab;
        int rage, blocks, manaShield, pendingBlast;

        /// <summary>Explosive elites that died this turn go off now. Returns true if the hero died.</summary>
        bool Blast()
        {
            if (pendingBlast <= 0) return false;
            int b = pendingBlast;
            pendingBlast = 0;
            return Hurt(b, "Explosion");
        }

        void Summon(List<Foe> foes, ref int i, Foe from, int art, string name, int hp, int atk)
        {
            if (foes.Count >= 6) return;
            var sk = new Foe
            {
                def = new MonsterDef { name = name, hp = hp, atk = atk, def = 0, spd = 1, undead = from.undead, art = art, skin = from.skin },
                name = name, hp = hp, max = hp, atk = atk, def_ = 0, spd = 1, undead = from.undead, art = art, skin = from.skin,
            };
            foes.Insert(0, sk);
            i++; // the summoner moved one place down
            var e = E(EvKind.Summon, art, sk.name);
            e.b = hp;
        }

        void HeroTurn(List<Foe> foes, int round, bool ally)
        {
            int target = FirstAlive(foes);
            if (target < 0) return;
            if (run.HasFx("rage")) rage = round - 1;
            HeroStrike(foes, target);
            if (Spd > foes[target].spd && round % 3 == 0)
            {
                target = FirstAlive(foes);
                if (target >= 0) HeroStrike(foes, target);
            }
            if (ally)
            {
                target = FirstAlive(foes);
                if (target >= 0) Strike(foes, target, 2, EvKind.AllyHit).s = "ally";
            }
            if (run.SetCount("archmage") >= 4 && round % 3 == 0)
            {
                int blast = Mathf.Max(1, Atk / 2);
                for (int k = 0; k < foes.Count; k++)
                    if (foes[k].hp > 0) Strike(foes, k, blast, EvKind.AllyHit).s = "arcane";
            }
        }

        void HeroStrike(List<Foe> foes, int target)
        {
            var fo = foes[target];
            if (fo.shieldHits > 0)
            {
                fo.shieldHits--;
                var sh = E(EvKind.HeroHit, 0, "shielded");
                sh.idx = target; sh.b = fo.hp;
                return;
            }
            int atk = Atk + rage;
            if (run.hero == "barbarian" && (run.hp * 2 < run.MaxHp || run.SetCount("bloodfury") >= 4)) atk = Mathf.RoundToInt(atk * 1.5f);
            int dmg = Hit(atk, fo.def_);
            if (run.HasFx("venom")) dmg += 2;
            if (fo.undead)
            {
                if (run.VsUndead > 0) dmg = Mathf.RoundToInt(dmg * (1f + run.VsUndead / 100f));
                if (run.HasFx("holy")) dmg *= 2;
                if (run.HasPerk("slayer")) dmg += 2;
            }
            bool crit = (run.Crit > 0 && rng.Next(100) < run.Crit) || backstab;
            backstab = false;
            if (crit) dmg *= 2;
            if (firstBlow) { dmg *= 3; firstBlow = false; crit = true; }
            var hit = Strike(foes, target, dmg, EvKind.HeroHit);
            if (crit) hit.s = "crit";
            if (fo.hp <= 0 && run.HasFx("killheal")) Heal(3);
            if (run.HasFx("chain"))
                for (int k = 0; k < foes.Count; k++)
                    if (k != target && foes[k].hp > 0) { Strike(foes, k, Mathf.Max(1, dmg / 2), EvKind.AllyHit).s = "chain"; break; }
            if (run.Lifesteal > 0)
            {
                vampCarry += dmg * run.Lifesteal / 100f;
                int h = Mathf.FloorToInt(vampCarry);
                if (h > 0) { vampCarry -= h; Heal(h); }
            }
        }

        Ev Strike(List<Foe> foes, int target, int dmg, EvKind kind)
        {
            var fo = foes[target];
            fo.hp -= dmg;
            var e = E(kind, dmg);
            e.idx = target;
            e.b = Mathf.Max(0, fo.hp);
            if (fo.hp <= 0)
            {
                fo.hp = 0;
                E(EvKind.EnemyDie).idx = target;
                if (fo.Has("Explosive") && !fo.exploded) { fo.exploded = true; pendingBlast += Mathf.Max(1, fo.max / 4); E(EvKind.Text, 0, "It explodes!"); }
            }
            return e;
        }

        /// <summary>All living monsters act. Returns true if the hero died.</summary>
        bool FoesTurn(List<Foe> foes, int round)
        {
            for (int i = 0; i < foes.Count; i++)
            {
                var fo = foes[i];
                if (fo.hp <= 0) continue;
                if (N > 1)
                {
                    int tgt = PickTarget(fo);
                    if (tgt < 0) return true;
                    Use(tgt);
                }
                if (blocks > 0)
                {
                    blocks--;
                    var bl = E(EvKind.Dodge, 0, "Blocked!");
                    bl.idx = i;
                    continue;
                }
                if (run.Dodge > 0 && rng.Next(100) < run.Dodge)
                {
                    E(EvKind.Dodge, 0, "Dodge!").idx = i;
                    continue;
                }
                fo.attacks++;
                string kind = fo.def.bossKind;
                float atkF = fo.atk * fo.atkMul;
                if (fo.Has("Enraged") && fo.hp * 2 < fo.max) atkF *= 1.5f;
                float pierce = fo.def.pierce;
                bool big = false;
                if (kind == "frost" && fo.attacks % (fo.phase2 ? 2 : 3) == 0) { atkF *= 2f; big = true; }
                if (kind == "breath" && round % 3 == 0) { atkF *= 2.5f; pierce = Mathf.Max(pierce, 0.5f); big = true; E(EvKind.Text, 0, "Fire breath!"); }
                int effDef = Mathf.RoundToInt(Def * (1f - pierce));
                int dmg = Hit(Mathf.RoundToInt(atkF), effDef);
                if (manaShield > 0)
                {
                    int soak = Mathf.Min(manaShield, dmg);
                    manaShield -= soak;
                    dmg -= soak;
                    if (dmg <= 0) { var sh = E(EvKind.Dodge, soak, "Shield -" + soak); sh.idx = i; continue; }
                }
                run.hp -= dmg;
                var e = E(EvKind.EnemyHit, dmg);
                e.idx = i;
                if (big) e.s = "big";
                if (fo.Has("Vampiric") && fo.hp < fo.max)
                {
                    fo.hp = Mathf.Min(fo.max, fo.hp + Mathf.Max(1, dmg / 2));
                    var vh = E(EvKind.EnemyHeal, dmg / 2, "Vampiric");
                    vh.idx = i; vh.b = fo.hp;
                }
                if (fo.def.poison && Poisoned()) run.poison = Mathf.Max(run.poison, 3);
                if (run.Thorns > 0 && run.hp > 0)
                {
                    Strike(foes, i, run.Thorns, EvKind.AllyHit).s = "thorns";
                    if (fo.hp <= 0) continue;
                }
                if (fo.def.drain > 0)
                {
                    int dr = fo.def.drain * fo.drainMul;
                    run.hp -= dr;
                    fo.hp = Mathf.Min(fo.max, fo.hp + dr);
                    var d = E(EvKind.EnemyHeal, dr, "Drain");
                    d.idx = i;
                    d.b = fo.hp;
                }
                if (run.hp <= 0 && Dies(fo.name)) return true;
                if (kind == "spores" && i == foes.IndexOf(fo))
                {
                    int sp = 1 + (run.floor - 1) / 8;
                    if (Hurt(sp, "Spores")) return true;
                }
                if (fo.regen > 0 && fo.hp < fo.max)
                {
                    fo.hp = Mathf.Min(fo.max, fo.hp + fo.regen);
                    var h = E(EvKind.EnemyHeal, fo.regen);
                    h.idx = i;
                    h.b = fo.hp;
                }
                if (fo.summonEvery > 0 && round % fo.summonEvery == 0 && foes.Count < 6)
                {
                    if (fo.def.bossKind != null) Summon(foes, ref i, fo, fo.def.summonArt, fo.def.summonName, 5 + (run.floor - 1), 3 + (run.floor - 1) / 2);
                    else Summon(foes, ref i, fo, fo.art, "Small " + fo.def.name, Mathf.Max(2, fo.max * 2 / 5), Mathf.Max(1, fo.atk - 1));
                }
                // bosses change tactics at half HP
                if (kind != null && !fo.phase2 && fo.hp > 0 && fo.hp * 2 <= fo.max)
                {
                    fo.phase2 = true;
                    string what = "";
                    switch (kind)
                    {
                        case "warden": fo.summonEvery = 2; fo.atk += 2; what = "The Warden roars: skeletons rise faster"; break;
                        case "lich":
                            fo.drainMul = 2; what = "The Lich King draws on the dead";
                            Summon(foes, ref i, fo, 10, "Risen Skeleton", 5 + (run.floor - 1), 3 + (run.floor - 1) / 2);
                            Summon(foes, ref i, fo, 10, "Risen Skeleton", 5 + (run.floor - 1), 3 + (run.floor - 1) / 2);
                            break;
                        case "spores": fo.summonEvery = 2; what = "The spores thicken"; break;
                        case "enrage": fo.atkMul = 1.5f; what = "The demon rages: +50% ATK"; break;
                        case "frost": fo.hp = Mathf.Min(fo.max, fo.hp + fo.max / 5); what = "The Yeti King howls and heals"; break;
                        case "breath": fo.atkMul = 1.3f; fo.regen = 3; what = "The dragon's scales glow: +30% ATK"; break;
                    }
                    var ph = E(EvKind.Phase, fo.hp, what);
                    ph.idx = i; ph.b = fo.hp;
                }
            }
            return false;
        }

        /// <summary>Co-op: monsters hit a random hero; bosses go for the weakest half the time.</summary>
        int PickTarget(Foe fo)
        {
            var alive = new List<int>();
            for (int k = 0; k < N; k++) if (Alive(k)) alive.Add(k);
            if (alive.Count == 0) return -1;
            if (fo.def.bossKind != null && rng.Next(2) == 0)
            {
                int w = alive[0];
                foreach (int k in alive) if (party[k].hp * party[w].MaxHp < party[w].hp * party[k].MaxHp) w = k;
                return w;
            }
            return alive[rng.Next(alive.Count)];
        }

        /// <summary>Team combos: two living heroes of different classes make a duo move every third round.</summary>
        bool Duo(List<Foe> foes)
        {
            int a = -1, b = -1;
            for (int k = 0; k < N && b < 0; k++)
            {
                if (!Alive(k)) continue;
                if (a < 0) a = k;
                else if (party[k].hero != party[a].hero) b = k;
            }
            if (a < 0 || b < 0) return false;
            int t = FirstAlive(foes);
            if (t < 0) return false;
            string x = party[a].hero, y = party[b].hero;
            bool Pair(string p, string q) => (x == p && y == q) || (x == q && y == p);
            string name; int dmg = Mathf.Max(1, (party[a].Atk + party[b].Atk) / 2);
            if (Pair("paladin", "wizard")) name = "Aegis Bolt";
            else if (Pair("rogue", "barbarian")) { name = "Stagger & Stab"; dmg = dmg * 3 / 2; }
            else if (x == "cleric" || y == "cleric") name = "Holy Light";
            else if (x == "wizard" || y == "wizard") name = "Arcane Edge";
            else if (x == "paladin" || y == "paladin") name = "Shield Rush";
            else name = "Twin Strike";
            Use(a);
            var e = Strike(foes, t, dmg, EvKind.AllyHit);
            e.s = "duo: " + name;
            if (name == "Holy Light") for (int k = 0; k < N; k++) if (Alive(k)) { Use(k); Heal(Mathf.Max(1, run.MaxHp / 10)); }
            if (name == "Aegis Bolt") { Use(party[a].hero == "paladin" ? a : b); blocks++; }
            return true;
        }

        static int FirstAlive(List<Foe> foes)
        {
            for (int i = 0; i < foes.Count; i++) if (foes[i].hp > 0) return i;
            return -1;
        }
    }
}
