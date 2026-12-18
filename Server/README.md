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

## Sécurité

**Connexion**
- Tout passe en TLS 1.2 ou 1.3 (`wss://`, certificat Let's Encrypt renouvelé par Caddy). Le jeu refuse toute adresse en clair hors de l'éditeur.
- Le compte est le compte Apple : le serveur vérifie la signature du jeton d'Apple, l'émetteur, la date et l'application.
- Il rend ensuite une session aléatoire de 256 bits. La base n'en garde que l'empreinte SHA-256, et 10 sessions au plus par commandant.
- Sur l'iPhone, la session est rangée dans le trousseau d'iOS (`Assets/Plugins/iOS/GTKeychain.mm`). Elle est chiffrée, propre à l'appareil et exclue des sauvegardes.

**Abus** (`Guard.cs`, `Connection.cs`)
- Au plus 32 connexions par adresse IP, et 2000 au total.
- Après 10 identifications ratées en 15 minutes, l'adresse est bloquée 15 minutes.
- Débit : 15 messages par seconde, avec des rafales de 60. Un jeu qui insiste est déconnecté.
- Un message fait au plus 64 Ko. Le hello doit arriver dans les 15 secondes.
- Un jeu qui ne lit plus ce qu'on lui envoie est déconnecté.
- Les clés d'Apple sont relues au plus une fois toutes les 5 minutes.

**Données reçues**
- Chaque ordre est vérifié par le serveur : il ne s'applique qu'à l'empire du joueur, et seulement à ses planètes et ses flottes.
- Les valeurs reçues sont contrôlées : types connus, index dans les bornes, montants positifs et couverts, points ramenés sur la carte.
- Les noms sont filtrés (`Core/Names.cs`). Toutes les requêtes SQL sont paramétrées.

**Stockage**
- La base SQLite est dans un volume Docker. Elle n'est lisible que par le compte `app` du conteneur (droits 600 et 700).
- Ce qui est effacé est écrasé dans le fichier (`secure_delete`).
- Une copie est faite chaque jour dans `/data/backups`, et les 7 dernières sont gardées. Ces copies restent sur le même serveur : il faudra un jour en envoyer une ailleurs.
- La base ne contient ni e-mail ni nom réel : seulement l'identifiant Apple propre à l'app, le nom de commandant, le score et les parties.

**Conteneurs** (`docker-compose.yml`)
- Seul Caddy est exposé (ports 80 et 443). Le serveur de jeu n'est joignable que par le réseau interne de Docker.
- Le serveur ne tourne pas en root.
- Système de fichiers en lecture seule, aucun privilège Linux, `no-new-privileges`.
- Mémoire et nombre de processus limités, journaux plafonnés.
- Caddy ne laisse passer que `/`, `/ws`, `/health` et `/leaderboard`. Il ajoute les en-têtes de sécurité (HSTS, CSP…).

**Machine**
- SSH par clé uniquement (`/etc/ssh/sshd_config.d/00-galactical.conf`) : pas de mot de passe, 3 essais au plus.
- fail2ban bannit 1 h une adresse après 5 échecs SSH en 10 minutes.
- Pare-feu ufw : seuls les ports 22, 80 et 443 sont ouverts.
- Mises à jour de sécurité automatiques, avec redémarrage à 5 h si nécessaire. Les parties sont sauvegardées à l'arrêt et reprennent ensuite.
- Réglages réseau du noyau durcis (`/etc/sysctl.d/90-galactical.conf`).

## Limites à connaître

- **Achats :** les Cristaux et les peuples achetés sont gardés sur le téléphone. Le serveur croit le jeu sur parole quand il dit quels peuples sont débloqués. Avant une sortie publique, il faudra les vérifier sur le serveur (reçus App Store).
- **Un seul serveur :** toutes les parties tournent dans un seul processus. Ce processus suffit pour des dizaines de parties simultanées. Au-delà, il faudra répartir les parties sur plusieurs serveurs.
