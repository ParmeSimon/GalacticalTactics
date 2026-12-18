# Serveur des parties en ligne

Le serveur fait tourner les parties multijoueur : salons, partie en temps réel (IA, combats, diplomatie), sauvegardes et classement Elo.
Il compile les règles du jeu directement depuis `Assets/Scripts/Core` : une règle modifiée dans le jeu l'est aussi sur le serveur (il faut le redéployer).

- Les jeux se connectent en WebSocket sur `/ws`. Ils envoient leurs ordres, et le serveur leur renvoie l'état de la partie chaque seconde.
- La vitesse est fixe : x2 (`GameConfig.OnlineSpeed`).
- Un joueur qui se déconnecte laisse son empire à l'IA jusqu'à son retour.
- Quand plus personne n'est connecté, la partie est mise en pause et sauvegardée. Elle se reprend depuis « Mes parties ».
- La partie se termine quand il ne reste qu'un commandant avec des planètes. Le classement Elo est mis à jour si au moins deux commandants jouaient.
- La base de données est un seul fichier SQLite (`/data/galactical.db` dans Docker). Pour la sauvegarder, il suffit de copier ce fichier.

## Tester sur votre PC

```
cd Server/src
set GT_DEV=1
dotnet run
```

Le serveur écoute sur `ws://localhost:8080/ws`. C'est l'adresse par défaut du jeu, dans `Assets/Resources/server_url.txt`.

`GT_DEV=1` est le mode développement. Le serveur accepte alors l'éditeur Unity, qui n'a pas « Se connecter avec Apple » : l'éditeur envoie un identifiant `dev:…`. Ce mode ajoute aussi de faux commandants au classement et des salons à rejoindre (`GT_FAKES=0` pour les retirer).
**N'activez jamais ce mode sur le serveur public.**

Pour essayer à deux sur le même PC, lancez une copie du projet (ou une build Windows) en plus de l'éditeur. Chaque installation reçoit son propre identifiant de développement.

Tests : `dotnet test Server/tests`

## Mettre le serveur en ligne (≈ 5 € par mois)

### 1. Louer un petit serveur Linux

Un VPS avec 1 ou 2 vCPU et 2 Go de RAM, sous Ubuntu 24.04, suffit pour démarrer. Par exemple Hetzner CX22, OVH VPS ou Scaleway. Choisissez un centre de données en Europe.

### 2. Un nom de domaine

L'iPhone exige une connexion chiffrée (`wss://`), et il faut un nom de domaine pour obtenir le certificat.

1. Achetez un domaine, ou utilisez un sous-domaine d'un domaine que vous avez déjà, par exemple `jeu.mondomaine.fr`.
2. Dans la zone DNS du domaine, créez un enregistrement **A** qui pointe vers l'adresse IP du serveur.

### 3. Installer Docker et lancer le serveur

Connectez-vous au serveur, puis :

```
ssh root@IP_DU_SERVEUR
curl -fsSL https://get.docker.com | sh
git clone <adresse de votre dépôt> galactical && cd galactical
DOMAIN=jeu.mondomaine.fr docker compose -f Server/docker-compose.yml up -d --build
```

Caddy obtient le certificat HTTPS tout seul et le renouvelle tout seul. Les ports 80 et 443 doivent être ouverts.

Vérifiez que tout marche en ouvrant `https://jeu.mondomaine.fr/health` dans un navigateur. Le classement est visible sur `https://jeu.mondomaine.fr/leaderboard`.

### 4. Brancher le jeu

1. Dans `Assets/Resources/server_url.txt`, mettez `wss://jeu.mondomaine.fr/ws`.
2. C'est tout pour l'identification : le compte en ligne est le compte Apple du joueur. Le serveur vérifie lui-même le jeton de « Se connecter avec Apple » (signature d'Apple, date, et l'app `com.galacticaltactics.game`), puis donne au jeu une session qu'il garde. Si l'identifiant de l'app change un jour, relancez avec `GT_APPLE_BUNDLE_ID=<nouvel identifiant>`.

### Comptes des joueurs

- Le compte suit le compte Apple : même commandant sur un autre iPhone ou après une réinstallation.
- À la première connexion, le joueur choisit son nom de commandant : 3 à 16 caractères, unique (sans tenir compte des majuscules, accents et tirets), avec une liste de mots refusés (`Assets/Scripts/Core/Names.cs`).
- Il peut changer de nom ou supprimer son compte en ligne en touchant son nom en haut de l'écran Multijoueur (la suppression est exigée par Apple).
- Une session inutilisée pendant 180 jours expire : le jeu repasse alors par Apple, sans rien demander au joueur.

### Mettre à jour

```
cd galactical && git pull
DOMAIN=jeu.mondomaine.fr docker compose -f Server/docker-compose.yml up -d --build
```

Les parties en cours sont sauvegardées à l'arrêt et toutes les minutes. Les joueurs les reprennent depuis « Mes parties ».

Si vous changez le protocole (les messages de `Assets/Scripts/Core/Protocol.cs`) d'une façon incompatible avec les jeux déjà installés, augmentez `Protocol.Version`. Le serveur demandera alors aux anciens jeux de se mettre à jour.

## Limites à connaître

- **Achats :** les Cristaux et les peuples achetés sont gardés sur le téléphone. Le serveur croit le jeu sur parole quand il dit quels peuples sont débloqués. Avant une sortie publique, il faudra les vérifier sur le serveur (reçus App Store).
- **Un seul serveur :** toutes les parties tournent dans un seul processus. Ce processus suffit pour des dizaines de parties simultanées. Au-delà, il faudra répartir les parties sur plusieurs serveurs.
