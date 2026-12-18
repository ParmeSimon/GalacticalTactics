using System;
using System.Collections.Generic;
using System.Linq;

namespace GalacticTactics.Core
{
    /// <summary>
    /// Relation officielle entre deux empires. Numéros fixes (sauvegardes) : 0 = guerre, comme avant la diplomatie.
    /// Neutre : premier contact, pas d'accord mais pas de combat ; il faut déclarer la guerre pour attaquer.
    /// </summary>
    public enum Relation { Guerre = 0, Paix = 1, Alliance = 2, Neutre = 3 }

    /// <summary>Accord proposé, par le joueur ou par un rival. Numéros fixes (sauvegardes).</summary>
    public enum Treaty { Aucun = 0, Paix = 1, Commerce = 2, Alliance = 3 }

    /// <summary>
    /// Diplomatie entre le joueur et les empires qu'il a découverts (une de leurs planètes ou de leurs flottes repérée par radar,
    /// ou un combat). On les découvre neutres : ni accord ni combat, jusqu'à ce que l'un des deux déclare la guerre.
    /// Les empires de l'IA restent en guerre entre eux.
    /// Chaque rival de l'IA a une opinion du joueur (-100 à 100) : elle glisse vers une valeur naturelle (caractère de la race, accords),
    /// monte avec les cadeaux et baisse avec les combats. Un accord est accepté dès que l'opinion atteint le seuil affiché.
    /// - Paix : plus aucun combat. - Commerce : revenus en plus pour les deux. - Alliance : radars partagés.
    /// Trahir (déclarer la guerre à un peuple en paix avec nous) : il refuse tout accord pendant très longtemps, de plus en plus
    /// à chaque trahison. Seul l'argent raccourcit sa rancune.
    /// Le caractère de chaque race est dans AiDoctrine.
    ///
    /// En ligne, chaque paire d'empires a sa relation (GameState.bonds). Les règles ci-dessous lisent toujours les champs
    /// de l'empire rival du point de vue de s.playerEmpireId : View copie la relation de chaque empire avec ce joueur dans
    /// ses champs (Load), puis les range (Store). Entre humains, une proposition attend la réponse de l'autre commandant.
    /// </summary>
    public static class Diplomacy
    {
        // ---- Réglages ----
        public const float TradeIncome = 0.05f;        // revenus en plus par accord commercial, pour chacun des deux
        public const int PeaceFrom = 15;               // opinion demandée pour la paix, à forces égales
        public const int AllianceOpinion = 60;         // opinion demandée pour une alliance
        public const long GiftUnit = 25000;
        public const float GiftOpinion = 6f;           // opinion gagnée par tranche de GiftUnit
        public static readonly long[] Gifts = { 25000, 100000 };
        const float DriftPerMin = 1f;                  // vitesse à laquelle l'opinion rejoint sa valeur naturelle
        const float PeaceOpinion = 10, TradeOpinion = 15, AllyOpinion = 20, WarOpinion = -10;
        const float BattleOpinion = -3, ConquestOpinion = -15;
        const float BetrayalOpinion = -40, ReputationOpinion = -10; // déclarer la guerre : la victime, puis les autres
        const float BetrayedOpinion = -50;             // opinion d'un peuple trahi, au mieux
        const float AggressionOpinion = -20;           // déclarer la guerre à un peuple neutre (ce n'est pas une trahison)
        public const float DistrustMinutes = 60;       // rancune après une trahison (x nombre de trahisons)
        const float AllyDistrust = 1.5f;               // trahir un allié est pire
        const float GiftForgiveness = 5f;              // minutes de rancune effacées par tranche de GiftUnit
        public const float MinPeaceMinutes = 10;       // un rival respecte la paix au moins ce temps
        const float OfferMinutes = 3, OfferPause = 10; // durée d'une proposition, délai avant la suivante
        public const float HumanOfferMinutes = 5;      // en ligne : temps laissé à un commandant pour répondre
        const double HostileChance = 0.15;             // chaque minute, chance qu'un voisin neutre mal disposé attaque

        // ---------------- État ----------------

        /// <summary>Commandant humain d'une partie en ligne (en solo, le seul humain est le joueur).</summary>
        public static bool IsHuman(GameState s, EmpireData e) => s.multiplayer && e != null && e.isPlayer;

        public static bool AtWar(GameState s, int a, int b)
        {
            if (a == b) return false;
            if (s.multiplayer)
            {
                // Les empires de l'IA se battent toujours entre eux ; un humain n'est en guerre qu'après une déclaration.
                if (!(s.Empire(a)?.isPlayer ?? false) && !(s.Empire(b)?.isPlayer ?? false)) return true;
                return Find(s, a, b)?.relation == Relation.Guerre;
            }
            if (a != s.playerEmpireId && b != s.playerEmpireId) return true; // les rivaux se battent toujours entre eux
            var rival = s.Empire(a == s.playerEmpireId ? b : a);
            return rival == null || rival.relation == Relation.Guerre;
        }

        /// <summary>Ces deux empires sont alliés (radars partagés).</summary>
        public static bool Allied(GameState s, int a, int b)
        {
            if (a == b) return false;
            if (s.multiplayer) return Find(s, a, b)?.relation == Relation.Alliance;
            if (a != s.playerEmpireId && b != s.playerEmpireId) return false;
            return s.Empire(a == s.playerEmpireId ? b : a)?.relation == Relation.Alliance;
        }

        public static bool IsAlive(GameState s, EmpireData e) => s.stars.Exists(st => st.ownerId == e.id);

        /// <summary>Empires découverts par le joueur.</summary>
        public static IEnumerable<EmpireData> Known(GameState s) => s.empires.Where(e => e.id != s.playerEmpireId && e.met);

        // ---------------- Relations par paire (en ligne) ----------------

        static List<Bond> indexed;
        static int indexedCount;
        static readonly Dictionary<long, Bond> index = new();

        static long Key(int owner, int other) => ((long)owner << 32) | (uint)other;

        /// <summary>Relation de owner envers other, ou null si elle n'existe pas encore (neutres, inconnus).</summary>
        public static Bond Find(GameState s, int owner, int other)
        {
            if (!ReferenceEquals(indexed, s.bonds) || indexedCount != s.bonds.Count)
            {
                index.Clear();
                foreach (var b in s.bonds) index[Key(b.owner, b.other)] = b;
                indexed = s.bonds;
                indexedCount = s.bonds.Count;
            }
            return index.TryGetValue(Key(owner, other), out var found) ? found : null;
        }

        /// <summary>Relation de owner envers other, créée (neutre) si besoin.</summary>
        public static Bond Bond(GameState s, int owner, int other)
        {
            var b = Find(s, owner, other);
            if (b != null) return b;
            b = new Bond { owner = owner, other = other };
            s.bonds.Add(b);
            return b;
        }

        /// <summary>En ligne : copie la relation de chaque empire avec viewer dans ses propres champs (sans effet en solo).</summary>
        public static void Load(GameState s, int viewer)
        {
            if (!s.multiplayer) return;
            foreach (var e in s.empires)
            {
                if (e.id == viewer) continue;
                var b = Find(s, e.id, viewer) ?? Neutral;
                e.met = b.met;
                e.relation = b.relation;
                e.trade = b.trade;
                e.opinion = b.opinion;
                e.peaceSince = b.peaceSince;
                e.offer = b.offer;
                e.offerUntil = b.offerUntil;
                e.offerAfter = b.offerAfter;
                e.distrust = b.distrust;
                e.betrayals = b.betrayals;
            }
        }

        static readonly Bond Neutral = new();

        /// <summary>
        /// En ligne : range les champs de chaque empire dans sa relation avec viewer. La relation, le commerce et la date de paix
        /// valent pour les deux sens.
        /// </summary>
        public static void Store(GameState s, int viewer)
        {
            if (!s.multiplayer) return;
            foreach (var e in s.empires)
            {
                if (e.id == viewer) continue;
                var known = Find(s, e.id, viewer);
                if (known == null && !e.met) continue; // rien à ranger : pas encore de contact
                var b = known ?? Bond(s, e.id, viewer);
                b.met = e.met;
                b.relation = e.relation;
                b.trade = e.trade;
                b.opinion = e.opinion;
                b.peaceSince = e.peaceSince;
                b.offer = e.offer;
                b.offerUntil = e.offerUntil;
                b.offerAfter = e.offerAfter;
                b.distrust = e.distrust;
                b.betrayals = e.betrayals;
                var back = Bond(s, viewer, e.id);
                back.met |= e.met;
                back.relation = e.relation;
                back.trade = e.trade;
                back.peaceSince = e.peaceSince;
            }
        }

        /// <summary>Exécute action du point de vue de viewer (en ligne : avec ses relations), puis range les changements.</summary>
        public static void View(GameState s, int viewer, Action action)
        {
            int saved = s.playerEmpireId;
            s.playerEmpireId = viewer;
            Load(s, viewer);
            try { action(); }
            finally
            {
                Store(s, viewer);
                s.playerEmpireId = saved;
                if (saved != viewer) Load(s, saved);
            }
        }

        /// <summary>Premier contact : l'empire apparaît dans la diplomatie. Sans effet s'il est déjà connu.</summary>
        public static void Meet(GameState s, EmpireData e, List<string> events)
        {
            if (e == null || e.id == s.playerEmpireId || s.replica) return; // en ligne : le serveur décide (DiscoverAll)
            if (s.multiplayer) { MeetPair(s, e.id, s.playerEmpireId); return; }
            if (e.isPlayer || e.met) return;
            e.met = true;
            e.opinion = NaturalOpinion(s, e, ignoreWar: true);
            e.offerAfter = s.gameTime + 120;
            events?.Add(Loc.F("Premier contact avec les {0} : la diplomatie est ouverte.", Loc.T(e.name)));
        }

        /// <summary>En ligne : deux empires se découvrent (neutres, sauf deux empires de l'IA qui restent en guerre).</summary>
        static void MeetPair(GameState s, int a, int b)
        {
            foreach (var (owner, other) in new[] { (a, b), (b, a) })
            {
                var bond = Find(s, owner, other);
                if (bond is { met: true }) continue;
                bond ??= Bond(s, owner, other);
                bond.met = true;
                bond.offerAfter = s.gameTime + 120;
                var e = s.Empire(owner);
                if (e.isPlayer) continue;
                int saved = s.playerEmpireId;
                s.playerEmpireId = other;
                bond.opinion = Natural(s, e, bond.relation, bond.trade, ignoreWar: true);
                s.playerEmpireId = saved;
            }
        }

        /// <summary>
        /// En ligne (serveur) : chaque commandant découvre les empires dont une planète ou une flotte entre dans ses radars
        /// (planètes, alliés compris, et vaisseaux).
        /// </summary>
        public static void DiscoverAll(GameState s)
        {
            if (!s.multiplayer || s.replica) return;
            var sources = new List<(UnityEngine.Vector2 pos, float r)>();
            foreach (var h in s.empires)
            {
                if (!h.isPlayer) continue;
                sources.Clear();
                foreach (var st in s.stars)
                    if (st.ownerId == h.id || (st.IsOwned && Allied(s, h.id, st.ownerId))) sources.Add((st.Position, GameConfig.Radar(s, st)));
                foreach (var f in s.fleets)
                    if (f.ownerId == h.id) sources.Add((f.Position, GameConfig.ShipRadar(s, f)));
                if (sources.Count == 0) continue;
                foreach (var e in s.empires)
                {
                    if (e.id == h.id || Find(s, e.id, h.id) is { met: true }) continue;
                    bool seen = s.stars.Exists(st => st.ownerId == e.id && Inside(sources, st.Position))
                             || s.fleets.Exists(f => f.ownerId == e.id && Inside(sources, f.Position) && !Equipment.IsStealthy(e, f));
                    if (seen) MeetPair(s, e.id, h.id);
                }
            }
        }

        static bool Inside(List<(UnityEngine.Vector2 pos, float r)> sources, UnityEngine.Vector2 p)
        {
            foreach (var (pos, r) in sources)
                if ((p - pos).sqrMagnitude <= r * r) return true;
            return false;
        }

        /// <summary>Opinion vers laquelle le rival revient avec le temps.</summary>
        public static float NaturalOpinion(GameState s, EmpireData e, bool ignoreWar = false) =>
            Natural(s, e, e.relation, e.trade, ignoreWar);

        static float Natural(GameState s, EmpireData e, Relation relation, bool trade, bool ignoreWar)
        {
            float o = AiDoctrine.Get(e.raceId).Attitude + RaceCatalog.Of(s.Player).DiplomacyBonus;
            if (relation == Relation.Guerre) o += ignoreWar ? 0 : WarOpinion;
            else if (relation != Relation.Neutre) o += PeaceOpinion + (relation == Relation.Alliance ? AllyOpinion : 0);
            if (trade) o += TradeOpinion;
            return Clamp(o);
        }

        static float Clamp(float o) => Math.Max(-100f, Math.Min(100f, o));
        static void Change(EmpireData e, float delta) => e.opinion = Clamp(e.opinion + delta);

        static double Power(GameState s, EmpireData e) =>
            AiWar.Strength(e, s.fleets.Where(f => f.ownerId == e.id).SelectMany(f => f.Ships));

        /// <summary>Force des flottes du rival comparée à celles du joueur (1 : égales).</summary>
        public static double PowerRatio(GameState s, EmpireData e) => (Power(s, e) + 50) / (Power(s, s.Player) + 50);

        /// <summary>
        /// Ce que la puissance du joueur change au seuil de paix : un rival plus faible que lui signe plus facilement,
        /// un rival plus fort est plus exigeant. Les peuples guerriers y sont plus sensibles.
        /// </summary>
        static double Fear(GameState s, EmpireData e) =>
            Math.Max(-20, Math.Min(20, Math.Log(PowerRatio(s, e), 2) * 12)) * AiDoctrine.Get(e.raceId).RespectsForce;

        /// <summary>Opinion à partir de laquelle le rival accepte cet accord.</summary>
        public static int Required(GameState s, EmpireData e, Treaty t) => t switch
        {
            Treaty.Paix => PeaceFrom + (int)Math.Round(Fear(s, e)),
            Treaty.Commerce => AiDoctrine.Get(e.raceId).TradeFrom,
            Treaty.Alliance => AllianceOpinion,
            _ => 100,
        };

        /// <summary>L'accord est déjà signé (une alliance compte comme une paix).</summary>
        public static bool IsSigned(EmpireData e, Treaty t) => t switch
        {
            Treaty.Paix => e.relation == Relation.Paix || e.relation == Relation.Alliance,
            Treaty.Commerce => e.trade,
            Treaty.Alliance => e.relation == Relation.Alliance,
            _ => false,
        };

        /// <summary>L'accord a un sens dans la relation actuelle (sans compter l'opinion).</summary>
        static bool Possible(GameState s, EmpireData e, Treaty t, out string reason)
        {
            reason = null;
            if (e == null || e.id == s.playerEmpireId || !e.met) reason = Loc.T("Peuple inconnu");
            else if (!IsAlive(s, e)) reason = Loc.T("Empire vaincu");
            else if (IsSigned(e, t)) reason = Loc.T("En vigueur");
            else if (e.distrust > 0) reason = Loc.T("Vous les avez trahis");
            else if (t != Treaty.Paix && !IsSigned(e, Treaty.Paix)) reason = Loc.T("Faites d'abord la paix");
            return reason == null;
        }

        /// <summary>En ligne : la proposition que le joueur a faite à ce commandant et qui attend sa réponse.</summary>
        public static Treaty Pending(GameState s, EmpireData e)
        {
            if (!IsHuman(s, e)) return Treaty.Aucun;
            var b = Find(s, s.playerEmpireId, e.id);
            return b == null || s.gameTime > b.offerUntil ? Treaty.Aucun : b.offer;
        }

        // ---------------- Actions du joueur ----------------

        public static bool CanPropose(GameState s, EmpireData e, Treaty t, out string reason)
        {
            if (!Possible(s, e, t, out reason)) return false;
            if (IsHuman(s, e))
            {
                if (Pending(s, e) == Treaty.Aucun) return true;
                reason = Loc.T("Proposition envoyée");
                return false;
            }
            int required = Required(s, e, t);
            if (Math.Round(e.opinion) >= required) return true;
            reason = Loc.F("Opinion {0:+0;-0;0} requise", required);
            return false;
        }

        /// <summary>Un rival de l'IA signe tout de suite ; un commandant humain reçoit la proposition.</summary>
        public static bool Propose(GameState s, EmpireData e, Treaty t)
        {
            if (!CanPropose(s, e, t, out _)) return false;
            if (IsHuman(s, e))
            {
                if (e.offer == t) { Sign(s, e, t); return true; } // il proposait déjà la même chose : c'est signé
                var b = Bond(s, s.playerEmpireId, e.id);
                b.offer = t;
                b.offerUntil = s.gameTime + HumanOfferMinutes * 60;
                return true;
            }
            Sign(s, e, t);
            return true;
        }

        public static float GiftEffect(EmpireData e, long money) =>
            GiftOpinion * money / GiftUnit * AiDoctrine.Get(e.raceId).Greed;

        /// <summary>Minutes de rancune effacées par ce cadeau, si ce peuple a été trahi.</summary>
        public static float Forgiveness(EmpireData e, long money) =>
            GiftForgiveness * money / GiftUnit * AiDoctrine.Get(e.raceId).Greed;

        public static bool CanGive(GameState s, EmpireData e, long money) =>
            e != null && e.id != s.playerEmpireId && e.met && money > 0 && s.Player.money >= money
            && (IsHuman(s, e) || e.opinion < 100 || e.distrust > 0) && IsAlive(s, e);

        public static bool Give(GameState s, EmpireData e, long money)
        {
            if (!CanGive(s, e, money)) return false;
            s.Player.money -= money;
            e.money += money;
            if (IsHuman(s, e)) return true; // entre commandants : un simple virement
            Change(e, GiftEffect(e, money));
            e.distrust = Math.Max(0f, e.distrust - Forgiveness(e, money));
            return true;
        }

        public static bool CanDeclareWar(GameState s, EmpireData e) =>
            e != null && e.id != s.playerEmpireId && e.met && e.relation != Relation.Guerre && IsAlive(s, e);

        /// <summary>
        /// Le joueur déclare la guerre. À un peuple neutre : il le prend mal, sans plus. À un peuple en paix : c'est une trahison,
        /// tous les accords tombent, ce peuple ne lui fait plus confiance, et les autres peuples découverts s'en souviennent.
        /// </summary>
        public static bool DeclareWar(GameState s, EmpireData e)
        {
            if (!CanDeclareWar(s, e)) return false;
            if (e.relation == Relation.Neutre)
            {
                BreakAll(s, e);
                Change(e, AggressionOpinion);
                return true;
            }
            e.betrayals++;
            e.distrust = DistrustMinutes * e.betrayals * (e.relation == Relation.Alliance ? AllyDistrust : 1f);
            BreakAll(s, e);
            e.opinion = Math.Min(BetrayedOpinion, Clamp(e.opinion + BetrayalOpinion));
            foreach (var other in Known(s))
                if (other != e) Change(other, ReputationOpinion);
            return true;
        }

        /// <summary>Réponse du joueur à la proposition en attente.</summary>
        public static bool Answer(GameState s, EmpireData e, bool accept)
        {
            if (e == null || e.offer == Treaty.Aucun) return false;
            var t = e.offer;
            e.offer = Treaty.Aucun;
            if (!accept) { Change(e, -3); return true; }
            if (!Possible(s, e, t, out _)) return false;
            Sign(s, e, t);
            return true;
        }

        static void Sign(GameState s, EmpireData e, Treaty t)
        {
            if (t == Treaty.Commerce) e.trade = true;
            else e.relation = t == Treaty.Alliance ? Relation.Alliance : Relation.Paix;
            e.offer = Treaty.Aucun;
            e.offerAfter = s.gameTime + OfferPause * 60;
            if (s.multiplayer && Find(s, s.playerEmpireId, e.id) is { } mine) mine.offer = Treaty.Aucun;
            Change(e, 5);
            if (t != Treaty.Paix) return;
            e.peaceSince = s.gameTime;
            if (!e.isPlayer) RecallFleets(s, e);
        }

        /// <summary>La paix est signée : les flottes du rival qui visaient le joueur rentrent chez elles.</summary>
        static void RecallFleets(GameState s, EmpireData e)
        {
            var home = s.Star(e.capitalStarId);
            if (home == null || home.ownerId != e.id) home = s.stars.Find(st => st.ownerId == e.id);
            if (home == null) return;
            foreach (var f in s.fleets)
                if (f.ownerId == e.id && s.Star(f.IsMoving ? f.targetStarId : f.starId)?.ownerId == s.playerEmpireId)
                    GameRules.OrderMove(f, home);
        }

        static void BreakAll(GameState s, EmpireData e)
        {
            e.relation = Relation.Guerre;
            e.trade = false;
            e.offer = Treaty.Aucun;
            e.offerAfter = s.gameTime + OfferPause * 60;
            if (s.multiplayer && Find(s, s.playerEmpireId, e.id) is { } mine) mine.offer = Treaty.Aucun;
        }

        // ---------------- Conséquences ----------------

        /// <summary>Une bataille a opposé le joueur à ce rival.</summary>
        public static void OnBattle(GameState s, int rivalId)
        {
            var e = s.Empire(rivalId);
            if (e == null || e.isPlayer) return;
            Meet(s, e, null);
            Change(e, BattleOpinion);
        }

        /// <summary>En ligne : une bataille spatiale ; l'empire de l'IA en veut au commandant humain d'en face.</summary>
        public static void OnClash(GameState s, int a, int b)
        {
            if (!s.multiplayer || s.replica) return;
            Resent(s, a, b, BattleOpinion);
            Resent(s, b, a, BattleOpinion);
        }

        static void Resent(GameState s, int ai, int human, float delta)
        {
            EmpireData e = s.Empire(ai), h = s.Empire(human);
            if (e == null || h == null || e.isPlayer || !h.isPlayer) return;
            MeetPair(s, ai, human);
            var b = Bond(s, ai, human);
            b.opinion = Clamp(b.opinion + delta);
        }

        /// <summary>Une planète change de camp (appelé par GameRules.Conquer).</summary>
        public static void OnConquest(GameState s, int oldOwner, int newOwner)
        {
            if (s.multiplayer)
            {
                if (!s.replica) Resent(s, oldOwner, newOwner, ConquestOpinion);
                return;
            }
            if (newOwner != s.playerEmpireId) return;
            var e = s.Empire(oldOwner);
            if (e == null || e.isPlayer) return;
            Meet(s, e, null);
            Change(e, ConquestOpinion);
        }

        /// <summary>Multiplicateur de revenus des accords commerciaux d'un empire.</summary>
        public static double TradeMultiplier(GameState s, EmpireData e)
        {
            if (s.multiplayer) return 1 + TradeIncome * s.bonds.Count(b => b.owner == e.id && b.trade);
            return 1 + TradeIncome * (e.isPlayer ? s.empires.Count(x => x.trade) : e.trade ? 1 : 0);
        }

        // ---------------- Au fil du temps ----------------

        public static void Tick(GameState s, float dt, List<string> events)
        {
            if (!s.multiplayer) { TickFor(s, dt, events); return; }
            if (s.replica) return; // le serveur fait vivre la diplomatie, les copies la reçoivent
            DiscoverAll(s);
            foreach (var h in s.empires)
                if (h.isPlayer) View(s, h.id, () => TickFor(s, dt, null)); // les commandants l'apprennent par l'instantané
        }

        /// <summary>Les relations des autres empires avec s.playerEmpireId.</summary>
        static void TickFor(GameState s, float dt, List<string> events)
        {
            bool newMinute = Math.Floor(s.gameTime / 60) > Math.Floor((s.gameTime - dt) / 60);
            foreach (var e in s.empires)
            {
                if (e.id == s.playerEmpireId || !e.met) continue;
                if (e.distrust > 0)
                {
                    e.distrust = Math.Max(0f, e.distrust - dt / 60f);
                    if (e.distrust <= 0 && IsAlive(s, e) && !e.isPlayer)
                        events?.Add(Loc.F("Les {0} ont digéré votre trahison : ils acceptent de nouveau de négocier.", Loc.T(e.name)));
                }
                if (e.offer != Treaty.Aucun && s.gameTime > e.offerUntil) e.offer = Treaty.Aucun;
                if (e.isPlayer) continue; // un commandant humain décide lui-même
                float gap = NaturalOpinion(s, e) - e.opinion, step = DriftPerMin * dt / 60f;
                e.opinion += Math.Max(-step, Math.Min(step, gap));
                if (newMinute) Decide(s, e, events);
            }
        }

        /// <summary>Une fois par minute : le rival peut déclarer la guerre, rompre la paix ou proposer un accord.</summary>
        static void Decide(GameState s, EmpireData e, List<string> events)
        {
            if (!IsAlive(s, e))
            {
                BreakAll(s, e); // plus de partenaire commercial ni de proposition
                return;
            }
            var doctrine = AiDoctrine.Get(e.raceId);
            if (e.relation == Relation.Neutre && !s.tutorial && Hostile(s, e, doctrine))
            {
                BreakAll(s, e);
                events?.Add(Loc.F("Les {0} vous déclarent la guerre !", Loc.T(e.name)));
                return;
            }
            if (IsSigned(e, Treaty.Paix) && e.opinion < doctrine.BreakBelow && s.gameTime >= e.peaceSince + MinPeaceMinutes * 60)
            {
                BreakAll(s, e);
                events?.Add(Loc.F("Les {0} rompent la paix et vous déclarent la guerre !", Loc.T(e.name)));
                return;
            }
            // Tutoriel : aucune proposition, la conquête de la colonie rivale reste possible.
            if (s.tutorial || e.offer != Treaty.Aucun || s.gameTime < e.offerAfter) return;
            foreach (var t in new[] { Treaty.Paix, Treaty.Commerce, Treaty.Alliance })
            {
                if (!Possible(s, e, t, out _) || e.opinion < Required(s, e, t) + 5) continue;
                if (Roll(s, e, 1) > 0.3) return; // pas tout de suite
                e.offer = t;
                e.offerUntil = s.gameTime + OfferMinutes * 60;
                e.offerAfter = e.offerUntil + OfferPause * 60;
                events?.Add(OfferText(e, t));
                return;
            }
        }

        /// <summary>Un voisin neutre attaque s'il déteste le joueur, ou s'il ne l'aime pas et que l'heure des offensives est venue.</summary>
        static bool Hostile(GameState s, EmpireData e, AiDoctrine doctrine)
        {
            if (e.opinion < doctrine.BreakBelow) return true;
            return e.opinion < 0 && s.gameTime >= doctrine.WarAfter * 60 && Roll(s, e, 2) < HostileChance;
        }

        static double Roll(GameState s, EmpireData e, int salt) =>
            new Random(s.seed ^ (e.id * 7919) ^ ((int)(s.gameTime / 60) * 104729) ^ (salt * 15485863)).NextDouble();

        /// <summary>Notification d'une proposition reçue.</summary>
        public static string OfferText(EmpireData e, Treaty t) => Loc.F(t switch
        {
            Treaty.Paix => "Les {0} vous proposent la paix : ouvrez la diplomatie pour répondre.",
            Treaty.Commerce => "Les {0} vous proposent un accord commercial : ouvrez la diplomatie pour répondre.",
            _ => "Les {0} vous proposent une alliance : ouvrez la diplomatie pour répondre.",
        }, e.Display);

        // ---------------- Textes ----------------

        public static string Name(Treaty t) => Loc.T(t switch
        {
            Treaty.Paix => "la paix",
            Treaty.Commerce => "un accord commercial",
            Treaty.Alliance => "une alliance",
            _ => "",
        });

        public static string Name(Relation r) => Loc.T(r switch
        {
            Relation.Paix => "En paix",
            Relation.Alliance => "Alliés",
            Relation.Neutre => "Neutres",
            _ => "En guerre",
        });

        public static string OpinionName(float o) =>
            Loc.T(o <= -50 ? "haine" : o <= -15 ? "hostile" : o < 15 ? "neutre" : o < 50 ? "cordiale" : "amicale");
    }
}
