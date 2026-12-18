using UnityEngine;

namespace GalacticTactics.Core
{
    /// <summary>Ce que fait une flotte : en orbite, en route, en train d'en rejoindre une autre, ou arrêtée dans l'espace.</summary>
    public enum FleetState { Orbite, Route, Jonction, Arret }

    /// <summary>Contenu de la fiche « flotte sélectionnée » : nom, compteurs, statut et temps restant (sans affichage).</summary>
    public readonly struct FleetSummary
    {
        /// <summary>Valeur de Seconds quand il n'y a pas de temps restant à afficher.</summary>
        const float NoTime = -1f;

        /// <summary>Nom du vaisseau s'il est seul, sinon « Flotte » (la composition est donnée par les compteurs).</summary>
        public readonly string Title;
        /// <summary>Navires principaux (vaisseaux colons compris).</summary>
        public readonly int Ships;
        /// <summary>Petits vaisseaux : chasseurs, super chasseurs, intercepteurs.</summary>
        public readonly int Fighters;
        /// <summary>Blindés embarqués.</summary>
        public readonly int Tanks;
        /// <summary>Blindés que la flotte peut emporter (0 = pas de soute).</summary>
        public readonly int TankCapacity;
        public readonly FleetState State;
        /// <summary>Statut lisible : « En orbite de Sol 1 », « En route vers Sol 2 »…</summary>
        public readonly string Status;
        /// <summary>Temps restant en secondes de jeu, -1 s'il n'y en a pas (orbite, arrêt, flotte à rejoindre en mouvement).</summary>
        public readonly float Seconds;

        FleetSummary(string title, int ships, int fighters, int tanks, int tankCapacity, FleetState state, string status, float seconds)
        {
            Title = title;
            Ships = ships;
            Fighters = fighters;
            Tanks = tanks;
            TankCapacity = tankCapacity;
            State = state;
            Status = status;
            Seconds = seconds;
        }

        public static FleetSummary Of(GameState s, FleetData f)
        {
            int ships = 0, fighters = 0;
            foreach (var t in f.Ships) // anciennes sauvegardes comprises : liste vide = un vaisseau, type
            {
                var d = GameConfig.Units[t];
                if (!d.IsShip) continue;
                if (d.IsFighter) fighters++;
                else ships++;
            }

            // Même priorité que les ordres : planète visée, flotte à rejoindre, point de l'espace, puis orbite ou arrêt.
            FleetState state;
            string status;
            float seconds = NoTime;
            if (s.Star(f.targetStarId) is { } dest)
            {
                state = FleetState.Route;
                status = Loc.F("En route vers {0}", dest.name);
                seconds = GameRules.TravelSeconds(f, dest);
            }
            else if (GameRules.JoinTarget(s, f) is { } joined)
            {
                state = FleetState.Jonction;
                status = Loc.F("Rejoint {0}", GameRules.FleetName(joined));
                if (!joined.IsMoving) seconds = GameRules.TravelSeconds(f, joined.Position);
            }
            else if (f.moveToPoint)
            {
                state = FleetState.Route;
                status = Loc.T("En route");
                seconds = GameRules.TravelSeconds(f, new Vector2(f.tx, f.ty));
            }
            else if (s.Star(f.starId) is { } at)
            {
                state = FleetState.Orbite;
                status = Loc.F("En orbite de {0}", at.name);
            }
            else
            {
                state = FleetState.Arret;
                status = Loc.T("À l'arrêt dans l'espace");
            }

            return new FleetSummary(f.Count == 1 ? GameRules.FleetName(f) : Loc.T("Flotte"), ships, fighters,
                f.CargoCount, Equipment.Capacity(s.Empire(f.ownerId), f), state, status, seconds);
        }
    }
}
