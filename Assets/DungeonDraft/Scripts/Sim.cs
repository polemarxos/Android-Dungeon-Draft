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
        public Item item;            // Gear: what was found
    }

    public class FloorResult
    {
        public bool died, victory;
        public int gold, xp, souls, over;
        public int goldBefore;
        public List<Item> found = new List<Item>();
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
            result.died = true;
            result.killer = killer;
            E(EvKind.HeroDie);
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
            FloorCurses();

            for (int i = 1; i < route.Count && !result.died; i++)
            {
                at = route[i];
                E(EvKind.Move);
                if (done.Contains(at)) continue;
                done.Add(at);

                if (run.PoisonRes >= 100) run.poison = 0;
                if (run.poison > 0)
                {
                    run.poison--;
                    if (Hurt(1, "Poison")) break;
                }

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
                    if (card.mon.mimic && !run.HasFx("lantern")) E(EvKind.Text, 0, "It's a Mimic!");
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
            bool kept = run.Stash(it);
            result.found.Add(it);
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
                    else Heal(Mathf.CeilToInt(run.MaxHp * (run.HasPerk("medic") ? 0.5f : 0.3f)));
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
            int f = run.floor - 1;
            var foe = new Foe
            {
                def = m, name = m.name,
                // monsters keep pace with the gear the hero finds (item level follows the floor)
                max = scale ? Mathf.RoundToInt(m.hp * (1f + HpK * f + HpK2 * f * f)) : m.hp,
                atk = m.atk + (scale ? (m.count > 1 ? Mathf.RoundToInt(f * AtkK * 0.6f) : Mathf.RoundToInt(f * AtkK)) : 0),
                def_ = m.def + (scale ? Mathf.RoundToInt(f * DefK) : 0),
                spd = m.spd, undead = m.undead, art = m.art, skin = m.skin,
            };
            // Ascension
            bool boss = m.summonEvery > 0 || m.drain > 0;
            float hpMul = 1f + (run.Asc(1) ? 0.1f : 0f) + (run.Asc(9) ? 0.15f : 0f) + (boss && run.Asc(5) ? 0.25f : 0f);
            // the second half of the dungeon (after the Warden) hits harder
            if (scale && run.floor > 5) { foe.max = Mathf.RoundToInt(foe.max * Act2Hp); foe.atk += Act2Atk; }
            if (boss) { foe.max = Mathf.RoundToInt(foe.max * BossHp); foe.atk += Mathf.RoundToInt(BossAtk * (run.floor >= 10 ? 1.5f : 1f)); }
            foe.max = Mathf.Max(1, Mathf.RoundToInt(foe.max * hpMul));
            if (run.Asc(4)) foe.atk += 1;
            if (boss && run.Asc(10)) foe.atk += 1;
            foe.hp = foe.max;
            return foe;
        }

        /// <summary>Armour soaks damage, but at least 30% of a hit always gets through (stacked DEF can't make you immune).</summary>
        public static int Hit(int atk, int def) => Mathf.Max(1, Mathf.Max(atk - def, Mathf.CeilToInt(atk * ArmourFloor)));
        public static float ArmourFloor = 0.3f;

        public static float Act2Hp = 1.3f; public static int Act2Atk = 3;
        public static float HpK = 0.3f, HpK2 = 0.04f, AtkK = 1.15f, DefK = 0.35f, BossHp = 1.35f, BossAtk = 2f;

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

            bool ally = run.HasFx("ally");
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
                float k = 0.15f * (run.SetCount("archmage") >= 2 ? 1.5f : 1f) * (run.HasFx("bigshield") ? 2f : 1f);
                manaShield = Mathf.Max(1, Mathf.RoundToInt(run.MaxHp * k));
                E(EvKind.Text, manaShield, "Mana Shield " + manaShield);
            }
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
                bool boss = rooms[0].type == CardType.Boss;
                if (boss)
                {
                    // the Warden's hoard: a piece of his set and a magic-or-better item
                    Found(Items.RollSet(run, rng));
                    Found(Items.Roll(run, meta, rng, 1, 4));
                }
                else Found(Items.Roll(run, meta, rng, 1, 4));
            }
            if (run.HasFx("bloodstone")) Heal(2);
            if (run.hero == "cleric") { E(EvKind.Text, 0, "Blessing"); Heal(Mathf.Max(1, Mathf.RoundToInt(run.MaxHp * (run.SetCount("saint") >= 4 ? 0.3f : 0.15f)))); }
            if (run.HasPerk("second_wind")) Heal(4);
            return true;
        }

        static bool AllDead(List<Foe> foes) { foreach (var f in foes) if (f.hp > 0) return false; return true; }

        bool firstBlow, backstab;
        int rage, blocks, manaShield;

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
                int effDef = Mathf.RoundToInt(Def * (1f - fo.def.pierce));
                int dmg = Hit(fo.atk, effDef);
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
                if (fo.def.poison && Poisoned()) run.poison = Mathf.Max(run.poison, 3);
                if (run.Thorns > 0 && run.hp > 0)
                {
                    Strike(foes, i, run.Thorns, EvKind.AllyHit).s = "thorns";
                    if (fo.hp <= 0) continue;
                }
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
