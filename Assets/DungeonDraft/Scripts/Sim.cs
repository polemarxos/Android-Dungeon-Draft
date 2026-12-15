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
        AllyHit,     // skeleton ally strikes enemy idx for a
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
    }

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
    }

    public class FloorResult
    {
        public bool died, victory;
        public int gold, xp, souls, over;
        public int goldBefore;
        public List<string> found = new List<string>();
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
        }

        readonly RunState run;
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

        public Sim(RunState run, Board board, Meta meta)
        {
            this.run = run;
            this.board = board;
            this.meta = meta;
            rng = run.Rng(5);
            combos = board.Combos();
        }

        int Atk => Mathf.Max(1, run.Atk + atkBuff);
        int Def => Mathf.Max(0, run.Def + defBuff);
        int Spd => Mathf.Max(0, run.Spd + spdBuff);

        Ev E(EvKind k, int a = 0, string s = null)
        {
            var e = new Ev { kind = k, cell = at, a = a, s = s, heroHp = run.hp, heroMax = run.MaxHp };
            events.Add(e);
            return e;
        }

        void Gold(int amount, string why = null)
        {
            if (amount > 0) amount = Mathf.Max(1, Mathf.RoundToInt(amount * run.GoldMul));
            run.gold = Mathf.Max(0, run.gold + amount);
            result.gold += amount;
            E(EvKind.Gold, amount, why);
        }

        void Heal(int amount)
        {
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
            if (run.revives > 0)
            {
                run.revives--;
                run.hp = Mathf.Max(1, Mathf.CeilToInt(run.MaxHp * 0.3f));
                E(EvKind.Revive, run.hp, "Second Chance!");
                return false;
            }
            run.hp = 0;
            result.died = true;
            result.killer = killer;
            E(EvKind.HeroDie);
            return true;
        }

        int TrapDamage(int d) => run.HasPerk("nimble") ? Mathf.Max(1, d / 2) : d;

        public void Run(List<Vector2Int> route)
        {
            result.goldBefore = run.gold;
            var done = new HashSet<Vector2Int> { GameInfo.Entrance };
            at = GameInfo.Entrance;

            for (int i = 1; i < route.Count && !result.died; i++)
            {
                at = route[i];
                E(EvKind.Move);
                if (done.Contains(at)) continue;
                done.Add(at);

                if (run.poison > 0 && !run.HasGear("silk_cloak"))
                {
                    run.poison--;
                    if (Hurt(1, "Poison")) break;
                }
                else if (run.HasGear("silk_cloak")) run.poison = 0;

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
                    run.gold += over * 4;
                    result.gold += over * 4;
                    result.souls += over;
                }
                result.souls += 1 + run.floor / 2;
                if (run.floor >= GameInfo.Floors) { result.victory = true; result.souls += 10; }
            }
            result.souls = Mathf.RoundToInt(result.souls * run.soulMul);
            run.souls += result.souls;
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
                    if (card.mon.mimic && !run.HasGear("lantern")) E(EvKind.Text, 0, "It's a Mimic!");
                    Fight(foes, card.name, nest);
                    break;
                }
                case CardType.Treasure: Treasure(card); break;
                case CardType.Support: Support(card); break;
                case CardType.Trap: Trap(card); break;
                case CardType.Curse: Curse(card); break;
            }
        }

        void Treasure(CardDef c)
        {
            bool pick = run.HasGear("lockpick");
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
                    var g = RunState.RollGear(meta, rng, blessed ? 1 : 0, blessed ? 2 : 1);
                    Found(g);
                    break;
                }
                case "relic_altar":
                {
                    if (!pick) { run.baseMaxHp = Mathf.Max(5, run.baseMaxHp - 5); run.ClampHp(); E(EvKind.Text, 0, "-5 Max HP"); }
                    else E(EvKind.Text, 0, "Lockpicked!");
                    var g = RunState.RollGear(meta, rng, 1, 3);
                    Found(g);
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

        void Found(GearDef g)
        {
            bool kept = run.Stash(g.id);
            result.found.Add(g.id);
            var e = E(EvKind.Gear, 0, g.id);
            e.b = kept ? 1 : 0;
        }

        void Support(CardDef c)
        {
            switch (c.id)
            {
                case "campfire":
                    if (board.HasCombo(combos, at, ComboKind.Bonfire)) Heal(run.MaxHp);
                    else Heal(Mathf.CeilToInt(run.MaxHp * (run.HasPerk("medic") ? 0.5f : 0.3f)));
                    break;
                case "shrine": atkBuff += 2; E(EvKind.Buff, 2, "+2 ATK"); break;
                case "library": run.extraDraw += 2; E(EvKind.Buff, 0, "+2 cards next floor"); break;
                case "fountain":
                    Heal(run.MaxHp);
                    run.deck.Remove("fountain");
                    E(EvKind.Text, 0, "The fountain runs dry");
                    break;
                case "blacksmith": run.weaponBonus++; E(EvKind.Buff, 1, "Weapon +1 ATK"); break;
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
            bool boots = run.HasGear("feather_boots");
            switch (c.id)
            {
                case "spike_hall": Hurt(TrapDamage(4), "Spikes"); break;
                case "collapsing_bridge":
                    if (boots) { E(EvKind.Text, 0, "Light on your feet"); spdBuff += 1; }
                    else if (rng.NextDouble() < 0.5) Hurt(TrapDamage(6), "The bridge collapsed");
                    else { spdBuff += 1; E(EvKind.Buff, 1, "+1 SPD"); }
                    break;
                case "gas_vent":
                    if (run.HasGear("silk_cloak")) E(EvKind.Text, 0, "Immune to poison");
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
                case "haunted_corridor": defBuff -= 2; E(EvKind.Buff, -2, "-2 DEF"); break;
                case "cursed_idol":
                    if (run.gold >= 10) Gold(-10, "The idol takes its due");
                    else Hurt(5, "Cursed Idol");
                    break;
                case "darkness": E(EvKind.Text, 0, "It's pitch dark..."); break;
            }
        }

        Foe MakeFoe(MonsterDef m, bool scale)
        {
            int f = run.floor - 1;
            var foe = new Foe
            {
                def = m, name = m.name,
                max = scale ? Mathf.RoundToInt(m.hp * (1f + 0.16f * f)) : m.hp,
                atk = m.atk + (scale ? (m.count > 1 ? f / 3 : (f + 1) / 2) : 0),
                def_ = m.def + (scale ? f / 4 : 0),
                spd = m.spd, undead = m.undead, art = m.art, skin = m.skin,
            };
            // Ascension
            bool boss = m.summonEvery > 0 || m.drain > 0;
            float hpMul = 1f + (run.Asc(1) ? 0.1f : 0f) + (run.Asc(9) ? 0.15f : 0f) + (boss && run.Asc(5) ? 0.25f : 0f);
            foe.max = Mathf.Max(1, Mathf.RoundToInt(foe.max * hpMul));
            if (run.Asc(4)) foe.atk += 1;
            if (boss && run.Asc(10)) foe.atk += 1;
            foe.hp = foe.max;
            return foe;
        }

        /// <summary>Returns true if the hero survives.</summary>
        bool Fight(List<CardDef> rooms, string title, bool nest = false)
        {
            var foes = new List<Foe>();
            int xp = 0, gold = 0;
            bool gearDrop = false;
            foreach (var room in rooms)
            {
                for (int k = 0; k < room.mon.count; k++) foes.Add(MakeFoe(room.mon, room.type != CardType.Boss));
                xp += room.mon.xp * room.mon.count;
                gold += room.mon.gold * room.mon.count;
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
            foreach (var fo in foes) { start.names.Add(fo.name); start.hps.Add(fo.hp); start.arts.Add(fo.art); start.skins.Add(fo.skin); }
            if (spikes) E(EvKind.Text, 0, "Spiked!");
            if (gas) E(EvKind.Text, 0, "Weakened by gas");

            if (board.HasCombo(combos, at, ComboKind.Scroll) && foes.Count > 0)
            {
                E(EvKind.Text, 0, "Spell scroll!");
                Strike(foes, 0, 10, EvKind.HeroHit);
            }

            bool ally = run.HasGear("warden_crown");
            int maxSpd = 0;
            foreach (var fo in foes) maxSpd = Mathf.Max(maxSpd, fo.spd);
            bool heroFirst = Spd >= maxSpd;

            for (int round = 1; round <= 80; round++)
            {
                if (AllDead(foes)) break;
                if (heroFirst)
                {
                    HeroTurn(foes, round, ally);
                    if (AllDead(foes)) break;
                    if (FoesTurn(foes, round)) return false;
                }
                else
                {
                    if (FoesTurn(foes, round)) return false;
                    HeroTurn(foes, round, ally);
                }
            }
            if (!AllDead(foes))
            {
                // stalemate guard: the hero wins a very long fight by exhaustion of the monsters
                foreach (var fo in foes) if (fo.hp > 0) { fo.hp = 0; E(EvKind.EnemyDie).idx = foes.IndexOf(fo); }
            }

            run.kills += foes.Count;
            E(EvKind.FightWon, 0, title);
            Gold(gold);
            Xp(xp);
            if (gearDrop)
            {
                var g = RunState.RollGear(meta, rng, rooms[0].type == CardType.Boss ? 1 : 0, 3);
                Found(g);
            }
            if (run.HasGear("bloodstone")) Heal(2);
            if (run.HasPerk("second_wind")) Heal(4);
            return true;
        }

        static bool AllDead(List<Foe> foes) { foreach (var f in foes) if (f.hp > 0) return false; return true; }

        void HeroTurn(List<Foe> foes, int round, bool ally)
        {
            int target = FirstAlive(foes);
            if (target < 0) return;
            HeroStrike(foes, target);
            if (Spd > foes[target].spd && round % 3 == 0)
            {
                target = FirstAlive(foes);
                if (target >= 0) HeroStrike(foes, target);
            }
            if (ally)
            {
                target = FirstAlive(foes);
                if (target >= 0) Strike(foes, target, 2, EvKind.AllyHit);
            }
        }

        void HeroStrike(List<Foe> foes, int target)
        {
            var fo = foes[target];
            int dmg = Mathf.Max(1, Atk - fo.def_);
            if (fo.undead)
            {
                if (run.HasGear("holy_mace")) dmg *= 2;
                if (run.HasPerk("slayer")) dmg += 2;
            }
            Strike(foes, target, dmg, EvKind.HeroHit);
            if (run.HasGear("vampire_fang"))
            {
                vampCarry += dmg * 0.25f;
                int h = Mathf.FloorToInt(vampCarry);
                if (h > 0) { vampCarry -= h; Heal(h); }
            }
        }

        void Strike(List<Foe> foes, int target, int dmg, EvKind kind)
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
            }
        }

        /// <summary>All living monsters act. Returns true if the hero died.</summary>
        bool FoesTurn(List<Foe> foes, int round)
        {
            for (int i = 0; i < foes.Count; i++)
            {
                var fo = foes[i];
                if (fo.hp <= 0) continue;
                int effDef = Mathf.RoundToInt(Def * (1f - fo.def.pierce));
                int dmg = Mathf.Max(1, fo.atk - effDef);
                run.hp -= dmg;
                var e = E(EvKind.EnemyHit, dmg);
                e.idx = i;
                if (fo.def.poison && !run.HasGear("silk_cloak")) run.poison = Mathf.Max(run.poison, 3);
                if (fo.def.drain > 0)
                {
                    run.hp -= fo.def.drain;
                    fo.hp = Mathf.Min(fo.max, fo.hp + fo.def.drain);
                    var d = E(EvKind.EnemyHeal, fo.def.drain, "Drain");
                    d.idx = i;
                    d.b = fo.hp;
                }
                if (run.hp <= 0 && Dies(fo.name)) return true;
                if (fo.def.regen > 0 && fo.hp < fo.max)
                {
                    fo.hp = Mathf.Min(fo.max, fo.hp + fo.def.regen);
                    var h = E(EvKind.EnemyHeal, fo.def.regen);
                    h.idx = i;
                    h.b = fo.hp;
                }
                if (fo.def.summonEvery > 0 && round % fo.def.summonEvery == 0 && foes.Count < 6)
                {
                    var sk = new Foe
                    {
                        def = new MonsterDef { name = "Risen Skeleton", hp = 5, atk = 3, def = 0, spd = 1, undead = true, art = 2, skin = Pal.H("E4DFCF") },
                        name = "Risen Skeleton", hp = 5, max = 5, atk = 3, def_ = 0, spd = 1, undead = true, art = 2, skin = Pal.H("E4DFCF"),
                    };
                    foes.Insert(0, sk);
                    i++; // the boss moved one place down
                    E(EvKind.Summon, 0, sk.name);
                }
            }
            return false;
        }

        static int FirstAlive(List<Foe> foes)
        {
            for (int i = 0; i < foes.Count; i++) if (foes[i].hp > 0) return i;
            return -1;
        }
    }
}
