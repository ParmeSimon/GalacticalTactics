using System;
using System.Collections.Generic;
using UnityEngine;

namespace GalacticTactics.Core
{
    // Données pures de la partie : sérialisées en JSON pour les sauvegardes.
    // Aucune logique d'affichage ici.

    [Serializable]
    public class ProductionItem
    {
        public bool isBuilding;
        public BuildingType building;
        public UnitType unit;
        public float total;    // unité : prix total en € (payé au fil de la fabrication) ; bâtiment : durée en secondes
        public float progress; // unité : € déjà dépensés ; bâtiment : secondes écoulées
        public int tileX = -1, tileY = -1; // emplacement du bâtiment sur la carte de la planète
        public long paid;      // prix à la commande (bâtiment : payé à la pose, remboursé si on l'annule)

        public float Ratio => total <= 0 ? 1 : Mathf.Clamp01(progress / total);
        public string Name => isBuilding ? GameConfig.Buildings[building].Name : GameConfig.Units[unit].Name;
    }

    /// <summary>Une planète de la carte (le point lumineux, autour de son étoile).</summary>
    [Serializable]
    public class StarData
    {
        public int id;
        public string name;
        /// <summary>Constellation (amas de planètes voisines) : « Sol » pour « Sol 3 ». Vide dans les anciennes sauvegardes.</summary>
        public string constellation;
        public float x, y;
        public StarClass starClass;
        public float scale = 1f;

        /// <summary>Vitesse de production de la planète, en % (50 à 210).</summary>
        public int fabrication = 100;
        /// <summary>Démographie : vitesse de croissance et capacité d'accueil des habitants, en % (50 à 210).</summary>
        public int demography = 100;

        public int ownerId = -1;
        public bool isCapital;
        public List<BuildingType> buildings = new();
        /// <summary>Case (coin arrière) de chaque bâtiment sur la carte de la planète, dans le même ordre que buildings.</summary>
        public List<Vector2Int> buildingTiles = new();
        public List<ProductionItem> queue = new();
        /// <summary>Nombre de blindés en garnison (tous modèles).</summary>
        public int armored;
        /// <summary>Modèles des blindés en garnison ; ceux qui manquent (anciennes sauvegardes) sont des blindés légers.</summary>
        public List<UnitType> garrison = new();

        /// <summary>Habitants (0 si la planète n'est pas colonisée).</summary>
        public double population;
        /// <summary>Moral des habitants, de 0 à 100.</summary>
        public float morale = Population.MoraleStart;
        /// <summary>Palier d'impôt fixé par le joueur (index dans Population.TaxLevels).</summary>
        public int taxLevel = Population.TaxDefault;

        public Vector2 Position => new(x, y);
        public bool IsOwned => ownerId >= 0;
        public bool Has(BuildingType b) => buildings.Contains(b);
        public bool IsQueued(BuildingType b) => queue.Exists(q => q.isBuilding && q.building == b);
        public int CountOf(BuildingType b) => buildings.FindAll(x => x == b).Count;
        public int QueuedCount(BuildingType b) => queue.FindAll(q => q.isBuilding && q.building == b).Count;
    }

    [Serializable]
    public class EmpireData
    {
        public int id;
        public string name;
        public string raceId;
        public Color color;
        public double money;
        /// <summary>Dirigé par un humain (le joueur en solo ; chaque commandant en multijoueur). Faux : l'IA le joue.</summary>
        public bool isPlayer;
        /// <summary>Multijoueur : identifiant (Unity Authentication) et nom du commandant humain. Vides en solo.</summary>
        public string playerId;
        public string commander;
        /// <summary>Multijoueur : le commandant est déconnecté, l'IA joue son empire en attendant son retour.</summary>
        public bool autopilot;
        /// <summary>Multijoueur : place d'arrivée (1 = vainqueur), 0 tant qu'il est en lice.</summary>
        public int placement;
        /// <summary>Nom affiché : « Solariens », ou « Solariens de Max » pour un commandant en ligne (deux humains peuvent avoir le même peuple).</summary>
        public string Display => string.IsNullOrEmpty(commander) ? Loc.T(name) : Loc.F("{0} de {1}", Loc.T(name), commander);
        public int capitalStarId;
        public float aiTimer;

        /// <summary>Niveau de radar de l'empire (index dans GameConfig.Radars).</summary>
        public int radarLevel;
        public bool radarUpgrading;
        public float radarProgress; // secondes accumulées vers le niveau suivant

        /// <summary>Technologies connues (identifiants de Research.Techs).</summary>
        public List<string> techs = new();
        /// <summary>Technologie en cours de recherche (null ou vide si aucune).</summary>
        public string researching;
        public float researchProgress; // secondes de recherche accumulées (à vitesse x1)
        /// <summary>Recherches arrêtées et leur avancement (gardé pour plus tard).</summary>
        public List<string> pausedTechs = new();
        public List<float> pausedProgress = new();
        /// <summary>Équipement choisi pour chaque modèle de vaisseau ou de blindé.</summary>
        public List<UnitDesign> designs = new();

        // ---- Diplomatie avec le joueur (rivaux seulement, voir Diplomacy) ----
        /// <summary>Découvert par le joueur.</summary>
        public bool met;
        public Relation relation;      // guerre par défaut, comme dans les anciennes sauvegardes
        public bool trade;             // accord commercial
        public float opinion;          // -100 à 100
        public double peaceSince;      // temps de jeu à la signature de la paix
        public Treaty offer;           // accord proposé au joueur, en attente de réponse
        public double offerUntil, offerAfter; // fin de cette proposition ; pas de nouvelle avant
        public float distrust;         // minutes de jeu avant de refaire confiance au joueur qui l'a trahi (0 : pas de rancune)
        public int betrayals;          // combien de fois le joueur l'a trahi
    }

    [Serializable]
    public class FleetData
    {
        public int id;
        public int ownerId;
        public UnitType type;              // vaisseau principal (affichage)
        public List<UnitType> ships = new(); // composition de la flotte (vide dans les anciennes sauvegardes : un seul vaisseau, type)
        public float x, y;
        public int starId = -1;       // planète où le vaisseau stationne (-1 en vol)
        public int targetStarId = -1; // destination (-1 si aucun ordre)
        public bool moveToPoint;      // déplacement vers un point de l'espace (tx, ty) plutôt qu'une planète
        public float tx, ty;
        public int targetFleetId;     // flotte à rejoindre pour fusionner (0 si aucune : les identifiants commencent à 1)
        /// <summary>Blindés embarqués (débarqués quand la flotte attaque une planète ennemie).</summary>
        public List<UnitType> cargo = new();

        public Vector2 Position
        {
            get => new(x, y);
            set { x = value.x; y = value.y; }
        }

        public bool IsMoving => targetStarId >= 0 || moveToPoint || targetFleetId > 0;

        public IEnumerable<UnitType> Ships => ships != null && ships.Count > 0 ? ships : new[] { type };
        public int Count => ships != null && ships.Count > 0 ? ships.Count : 1;
        public int CargoCount => cargo?.Count ?? 0;
    }

    [Serializable]
    public class GameState
    {
        public const int CurrentVersion = 6; // 2 : temps réel ; 3 : habitants, moral, impôts ; 4 : besoins ; 5 : carte des planètes ; 6 : recherche

        public int version = CurrentVersion;
        public string gameId;
        public int seed;
        public double gameTime; // secondes de jeu écoulées
        public Difficulty difficulty = Difficulty.Moyen;
        public MapSize mapSize = MapSize.Grande;
        public float width, height;
        public int playerEmpireId;
        public int nextFleetId = 1;
        public string lastSavedUtc;

        public List<StarData> stars = new();
        public List<EmpireData> empires = new();
        public List<FleetData> fleets = new();
        /// <summary>Planètes déjà repérées par le radar du joueur (brouillard de guerre).</summary>
        public List<int> knownStars = new();

        /// <summary>Partie guidée du tutoriel : jamais sauvegardée, le rival ne joue pas.</summary>
        public bool tutorial;
        /// <summary>Étape du tutoriel en cours (gardée si l'interface est reconstruite).</summary>
        public int tutorialStep;

        /// <summary>
        /// Partie en ligne : plusieurs empires humains (isPlayer), pas de diplomatie (tout le monde est en guerre)
        /// et tous les combats sont réglés automatiquement (AiWar). Jamais sauvegardée.
        /// </summary>
        public bool multiplayer;
        /// <summary>
        /// Multijoueur : relations entre chaque paire d'empires (vide en solo, où chaque rival garde sa relation avec le
        /// joueur dans ses propres champs). Voir Diplomacy.Load / Store.
        /// </summary>
        public List<Bond> bonds = new();
        /// <summary>Combats réglés automatiquement en multijoueur : chacun affiche ceux qui le concernent (CombatLog).</summary>
        public List<CombatRecord> combats = new();
        public int nextCombatId = 1;

        /// <summary>
        /// Copie locale d'une partie en ligne dont un autre appareil (l'hôte) fait autorité : l'IA et les combats ne
        /// tournent pas ici, l'état est corrigé par les instantanés de l'hôte (Replica). Jamais enregistré.
        /// </summary>
        [NonSerialized] public bool replica;

        public StarData Star(int id) => id >= 0 && id < stars.Count ? stars[id] : null;
        public EmpireData Empire(int id) => id >= 0 && id < empires.Count ? empires[id] : null;
        public EmpireData Player => Empire(playerEmpireId);
    }

    public class GameSetup
    {
        public string playerRaceId = "solarien";
        public Difficulty difficulty = Difficulty.Moyen;
        public MapSize mapSize = MapSize.Grande;
        /// <summary>Nombre de planètes imposé (tests) ; 0 = celui de la taille de carte.</summary>
        public int starCount;
        public int seed = Environment.TickCount;
        /// <summary>Petite galaxie guidée du tutoriel (seule la race compte).</summary>
        public bool tutorial;
        /// <summary>
        /// Multijoueur : un commandant humain par place, dans l'ordre (l'hôte d'abord). Les empires restants de la
        /// taille de carte sont joués par l'IA. Null en solo (playerRaceId seul).
        /// </summary>
        public List<PlayerSlot> players;
    }

    /// <summary>
    /// Ce qu'un empire (owner) pense d'un autre (other) en multijoueur : les mêmes champs que la diplomatie d'un rival
    /// avec le joueur en solo (EmpireData). La relation et le commerce valent pour les deux sens ; l'opinion, la rancune
    /// et la proposition en attente sont celles de owner.
    /// </summary>
    [Serializable]
    public class Bond
    {
        public int owner, other;
        public bool met;
        public Relation relation = Relation.Neutre;
        public bool trade;
        public float opinion;
        public double peaceSince;
        public Treaty offer;           // proposition de owner à other
        public double offerUntil, offerAfter;
        public float distrust;
        public int betrayals;
    }

    /// <summary>Un commandant humain d'une partie en ligne.</summary>
    [Serializable]
    public class PlayerSlot
    {
        public string playerId;
        public string name;
        public string raceId;
    }

    /// <summary>Combat réglé d'un coup (multijoueur) : de quoi prévenir chaque camp, dans sa langue.</summary>
    [Serializable]
    public class CombatRecord
    {
        public int id;
        public double time;
        public bool assault;          // débarquement sur une planète (sinon : bataille spatiale)
        public int starId = -1;       // planète attaquée, ou la plus proche de la bataille
        public int attackerId, defenderId;
        public int attackerLost, defenderLost; // vaisseaux (ou blindés) perdus
        public bool attackerWiped, defenderWiped;
        public bool conquered;        // débarquement réussi : la planète change de mains
    }
}
