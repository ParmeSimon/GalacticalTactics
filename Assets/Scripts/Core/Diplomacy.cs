using System;
using System.Collections.Generic;
using System.Linq;

namespace GalacticTactics.Core
{
    /// <summary>Relation officielle entre le joueur et un empire rival. Numéros fixes (sauvegardes) : 0 = guerre, comme avant la diplomatie.</summary>
    public enum Relation { Guerre = 0, Paix = 1, Alliance = 2 }

    /// <summary>Accord proposé, par le joueur ou par un rival. Numéros fixes (sauvegardes).</summary>
    public enum Treaty { Aucun = 0, Paix = 1, Commerce = 2, Alliance = 3 }

    /// <summary>
    /// Diplomatie entre le joueur et les rivaux qu'il a découverts (une de leurs planètes ou de leurs flottes repérée par radar,
    /// ou un combat). Les rivaux restent en guerre entre eux.
    /// Chaque rival a une opinion du joueur (-100 à 100) : elle glisse vers une valeur naturelle (caractère de la race, accords),
    /// monte avec les cadeaux et baisse avec les combats. Un accord est accepté dès que l'opinion atteint le seuil affiché.
    /// - Paix : plus aucun combat. - Commerce : revenus en plus pour les deux. - Alliance : radars partagés.
    /// Trahir (déclarer la guerre à un peuple en paix avec nous) : il refuse tout accord pendant très longtemps, de plus en plus
    /// à chaque trahison. Seul l'argent raccourcit sa rancune.
    /// Le caractère de chaque race est dans AiDoctrine.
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
        public const float DistrustMinutes = 60;       // rancune après une trahison (x nombre de trahisons)
        const float AllyDistrust = 1.5f;               // trahir un allié est pire
        const float GiftForgiveness = 5f;              // minutes de rancune effacées par tranche de GiftUnit
        public const float MinPeaceMinutes = 10;       // un rival respecte la paix au moins ce temps
        const float OfferMinutes = 3, OfferPause = 10; // durée d'une proposition, délai avant la suivante

        // ---------------- État ----------------

        public static bool AtWar(GameState s, int a, int b)
        {
            if (a == b) return false;
            if (a != s.playerEmpireId && b != s.playerEmpireId) return true; // les rivaux se battent toujours entre eux
            var rival = s.Empire(a == s.playerEmpireId ? b : a);
            return rival == null || rival.relation == Relation.Guerre;
        }

        public static bool IsAlive(GameState s, EmpireData e) => s.stars.Exists(st => st.ownerId == e.id);

        /// <summary>Rivaux découverts par le joueur.</summary>
        public static IEnumerable<EmpireData> Known(GameState s) => s.empires.Where(e => !e.isPlayer && e.met);

        /// <summary>Premier contact : le rival apparaît dans la diplomatie. Sans effet s'il est déjà connu.</summary>
        public static void Meet(GameState s, EmpireData e, List<string> events)
        {
            if (e == null || e.isPlayer || e.met) return;
            e.met = true;
            e.opinion = NaturalOpinion(s, e, ignoreWar: true);
            e.offerAfter = s.gameTime + 120;
            events?.Add(Loc.F("Premier contact avec les {0} : la diplomatie est ouverte.", Loc.T(e.name)));
        }

        /// <summary>Opinion vers laquelle le rival revient avec le temps.</summary>
        public static float NaturalOpinion(GameState s, EmpireData e, bool ignoreWar = false)
        {
            float o = AiDoctrine.Get(e.raceId).Attitude + RaceCatalog.Of(s.Player).DiplomacyBonus;
            if (e.relation == Relation.Guerre) o += ignoreWar ? 0 : WarOpinion;
            else o += PeaceOpinion + (e.relation == Relation.Alliance ? AllyOpinion : 0);
            if (e.trade) o += TradeOpinion;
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
            Treaty.Paix => e.relation != Relation.Guerre,
            Treaty.Commerce => e.trade,
            Treaty.Alliance => e.relation == Relation.Alliance,
            _ => false,
        };

        /// <summary>L'accord a un sens dans la relation actuelle (sans compter l'opinion).</summary>
        static bool Possible(GameState s, EmpireData e, Treaty t, out string reason)
        {
            reason = null;
            if (e == null || e.isPlayer || !e.met) reason = Loc.T("Peuple inconnu");
            else if (!IsAlive(s, e)) reason = Loc.T("Empire vaincu");
            else if (IsSigned(e, t)) reason = Loc.T("En vigueur");
            else if (e.distrust > 0) reason = Loc.T("Vous les avez trahis");
            else if (t != Treaty.Paix && e.relation == Relation.Guerre) reason = Loc.T("Faites d'abord la paix");
            return reason == null;
        }

        // ---------------- Actions du joueur ----------------

        public static bool CanPropose(GameState s, EmpireData e, Treaty t, out string reason)
        {
            if (!Possible(s, e, t, out reason)) return false;
            int required = Required(s, e, t);
            if (Math.Round(e.opinion) >= required) return true;
            reason = Loc.F("Opinion {0:+0;-0;0} requise", required);
            return false;
        }

        public static bool Propose(GameState s, EmpireData e, Treaty t)
        {
            if (!CanPropose(s, e, t, out _)) return false;
            Sign(s, e, t);
            return true;
        }

        public static float GiftEffect(EmpireData e, long money) =>
            GiftOpinion * money / GiftUnit * AiDoctrine.Get(e.raceId).Greed;

        /// <summary>Minutes de rancune effacées par ce cadeau, si ce peuple a été trahi.</summary>
        public static float Forgiveness(EmpireData e, long money) =>
            GiftForgiveness * money / GiftUnit * AiDoctrine.Get(e.raceId).Greed;

        public static bool CanGive(GameState s, EmpireData e, long money) =>
            e != null && !e.isPlayer && e.met && money > 0 && s.Player.money >= money && (e.opinion < 100 || e.distrust > 0) && IsAlive(s, e);

        public static bool Give(GameState s, EmpireData e, long money)
        {
            if (!CanGive(s, e, money)) return false;
            s.Player.money -= money;
            e.money += money;
            Change(e, GiftEffect(e, money));
            e.distrust = Math.Max(0f, e.distrust - Forgiveness(e, money));
            return true;
        }

        public static bool CanDeclareWar(GameState s, EmpireData e) =>
            e != null && !e.isPlayer && e.met && e.relation != Relation.Guerre && IsAlive(s, e);

        /// <summary>
        /// Le joueur rompt la paix : tous les accords tombent, ce peuple ne lui fait plus confiance,
        /// et les autres peuples découverts s'en souviennent.
        /// </summary>
        public static bool DeclareWar(GameState s, EmpireData e)
        {
            if (!CanDeclareWar(s, e)) return false;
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
            Change(e, 5);
            if (t != Treaty.Paix) return;
            e.peaceSince = s.gameTime;
            RecallFleets(s, e);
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

        /// <summary>Une planète change de camp (appelé par GameRules.Conquer).</summary>
        public static void OnConquest(GameState s, int oldOwner, int newOwner)
        {
            if (newOwner != s.playerEmpireId) return;
            var e = s.Empire(oldOwner);
            if (e == null || e.isPlayer) return;
            Meet(s, e, null);
            Change(e, ConquestOpinion);
        }

        /// <summary>Multiplicateur de revenus des accords commerciaux d'un empire.</summary>
        public static double TradeMultiplier(GameState s, EmpireData e) =>
            1 + TradeIncome * (e.isPlayer ? s.empires.Count(x => x.trade) : e.trade ? 1 : 0);

        // ---------------- Au fil du temps ----------------

        public static void Tick(GameState s, float dt, List<string> events)
        {
            bool newMinute = Math.Floor(s.gameTime / 60) > Math.Floor((s.gameTime - dt) / 60);
            foreach (var e in s.empires)
            {
                if (e.isPlayer || !e.met) continue;
                if (e.distrust > 0)
                {
                    e.distrust = Math.Max(0f, e.distrust - dt / 60f);
                    if (e.distrust <= 0 && IsAlive(s, e)) events?.Add(Loc.F("Les {0} ont digéré votre trahison : ils acceptent de nouveau de négocier.", Loc.T(e.name)));
                }
                float gap = NaturalOpinion(s, e) - e.opinion, step = DriftPerMin * dt / 60f;
                e.opinion += Math.Max(-step, Math.Min(step, gap));
                if (e.offer != Treaty.Aucun && s.gameTime > e.offerUntil) e.offer = Treaty.Aucun;
                if (newMinute) Decide(s, e, events);
            }
        }

        /// <summary>Une fois par minute : le rival peut rompre la paix ou proposer un accord.</summary>
        static void Decide(GameState s, EmpireData e, List<string> events)
        {
            if (!IsAlive(s, e))
            {
                BreakAll(s, e); // plus de partenaire commercial ni de proposition
                return;
            }
            if (e.relation != Relation.Guerre && e.opinion < AiDoctrine.Get(e.raceId).BreakBelow
                && s.gameTime >= e.peaceSince + MinPeaceMinutes * 60)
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
                if (new Random(s.seed ^ (e.id * 7919) ^ ((int)(s.gameTime / 60) * 104729)).NextDouble() > 0.3) return; // pas tout de suite
                e.offer = t;
                e.offerUntil = s.gameTime + OfferMinutes * 60;
                e.offerAfter = e.offerUntil + OfferPause * 60;
                events?.Add(Loc.F(t switch
                {
                    Treaty.Paix => "Les {0} vous proposent la paix : ouvrez la diplomatie pour répondre.",
                    Treaty.Commerce => "Les {0} vous proposent un accord commercial : ouvrez la diplomatie pour répondre.",
                    _ => "Les {0} vous proposent une alliance : ouvrez la diplomatie pour répondre.",
                }, Loc.T(e.name)));
                return;
            }
        }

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
            _ => "En guerre",
        });

        public static string OpinionName(float o) =>
            Loc.T(o <= -50 ? "haine" : o <= -15 ? "hostile" : o < 15 ? "neutre" : o < 50 ? "cordiale" : "amicale");
    }
}
