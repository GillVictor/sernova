# Résolution des problèmes

Fiche tenue au fil des essais : chaque problème rencontré sur un poste y est ajouté avec son
symptôme exact, sa cause et la marche à suivre. Commandes en PowerShell (Windows), lancées depuis le
dossier indiqué. Voir aussi le [guide d'essai](guide-essai.md).

## Le plus simple : un seul script
Dans le dossier `backend`, Docker Desktop lancé :
```powershell
powershell -ExecutionPolicy Bypass -File scripts\dev.ps1
```
Le script crée ou corrige `.env` (mot de passe local `servnova-dev`, port 55432), démarre la base,
aligne le mot de passe de la base sur `.env` sans effacer les données (P-05), enregistre la chaîne
de connexion (P-03) et lance l'API avec le profil `dev` (P-04). Options : `-DbPort 56432` pour un
autre port (P-02), `-Reset` pour effacer la base locale, `-NoRun` pour tout préparer sans lancer l'API.
Si une étape échoue, le message renvoie au bon point de cette fiche.

| N° | Symptôme (extrait du message) | Où |
|---|---|---|
| P-01 | `required variable POSTGRES_PASSWORD is missing a value` | `docker compose up -d` |
| P-02 | `ports are not available: exposing port TCP 127.0.0.1:5432` … `bind: Une tentative d'accès à un socket de manière interdite` | `docker compose up -d` |
| P-03 | `Could not find the global property 'UserSecretsId'` | `dotnet user-secrets set` |
| P-04 | `The secret Auth__SigningKey is required in Production` | `dotnet run` |
| P-05 | `password authentication failed for user "servnova"` | démarrage de l'API |
| P-07 | `403` et `"code": "PHONE_NOT_VERIFIED"` à la connexion | Postman, Swagger |
| P-06 | Écran blanc ou « Impossible de charger » dans l'application web | navigateur |
| P-11 | `Your local changes to the following files would be overwritten by checkout: apps/mobile/pubspec.lock` | `git switch`, `git checkout` |

---

## P-01 : mot de passe de la base absent
**Cause** : le fichier `backend/.env` n'existe pas. Aucun mot de passe n'est écrit dans le dépôt.
**Solution** (dossier `backend`) :
```powershell
Copy-Item .env.example .env
notepad .env        # remplacer change-me-locally par servnova-dev, enregistrer
docker compose up -d
```

## P-02 : Windows refuse le port 5432
**Cause** : soit Windows réserve une plage de ports qui contient 5432 (Hyper-V, WSL ou Docker
Desktop le font, la plage change à chaque redémarrage), soit un PostgreSQL installé sur le poste
utilise déjà ce port.
**Vérifier** :
```powershell
netsh interface ipv4 show excludedportrange protocol=tcp   # 5432 est-il dans une plage ?
Get-NetTCPConnection -LocalPort 5432 -ErrorAction SilentlyContinue   # un programme l'utilise-t-il ?
```
**Solution simple** : prendre un autre port pour la base sur le poste (dossier `backend`).
1. Dans `.env`, ajouter la ligne `DB_PORT=55432`.
2. Relancer :
```powershell
docker compose down
docker compose up -d
```
3. Utiliser ce même port dans la chaîne de connexion (P-03) : `Port=55432`.

Autre solution, si l'on tient à 5432 et que c'est une plage réservée : dans PowerShell lancé en
administrateur, `net stop winnat`, puis `docker compose up -d`, puis `net start winnat`.

## P-03 : UserSecretsId introuvable
**Cause** : la branche ouverte sur le poste est trop ancienne (avant le lot 1b, le projet de l'API
n'avait pas de `UserSecretsId`). C'est le cas de `main` tant que la PR #23 n'est pas fusionnée.
**Solution** (dossier `backend`) :
```powershell
git fetch
git checkout feat/lot2-offers-notifications
git pull
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=servnova;Username=servnova;Password=servnova-dev" --project src/ServNova.Api
```
Remplacer `5432` par `55432` si P-02 s'est produit, et `servnova-dev` par le mot de passe de `.env`.
Vérifier : `dotnet user-secrets list --project src/ServNova.Api`.

## P-04 : l'API démarre en Production
**Cause** : sans profil de lancement, l'API se croit en production et exige de vrais secrets (clé de
signature des jetons, etc.). C'est voulu : un serveur réel ne doit jamais démarrer avec des clés de
test. Sur `main` avant la PR #23, le profil `dev` n'existe pas encore (P-03).
**Solution** (dossier `backend`, sur la bonne branche) :
```powershell
dotnet run --project src/ServNova.Api --launch-profile dev
```
L'API écoute alors sur http://localhost:5080, en Development : migrations appliquées et données de
départ chargées. Vérifier : http://localhost:5080/api/v1/health répond `{"status":"ok"}`.

## P-05 : mot de passe refusé par la base
**Cause** : le mot de passe de la chaîne de connexion (P-03) n'est pas celui de `.env`, ou `.env` a
été modifié après le premier `docker compose up` (PostgreSQL garde le mot de passe de sa création).
Cas vu le 2026-12-18 : `.env` copié de `.env.example` sans remplacer `change-me-locally` au premier
`docker compose up -d`, puis chaîne de connexion avec `servnova-dev`.
**Solution** (dossier `backend`) :
```powershell
Select-String POSTGRES_PASSWORD .env     # doit afficher POSTGRES_PASSWORD=servnova-dev
notepad .env                             # sinon corriger la ligne et enregistrer
docker compose down -v                   # -v efface la base locale, recréée avec le bon mot de passe
docker compose up -d
dotnet run --project src/ServNova.Api --launch-profile dev
```
`docker compose down` sans `-v` ne suffit pas : le volume garde l'ancien mot de passe. Le compte et
les offres de test sont à recréer ensuite (les données de départ se rechargent seules).

## P-06 : l'application web n'affiche rien ou « Impossible de charger »
**Vérifier** dans l'ordre :
1. L'API tourne (P-04) et http://localhost:5080/api/v1/health répond.
2. L'application est lancée avec l'adresse de l'API :
   `flutter run -d chrome --web-port 8080 --dart-define=API_BASE_URL=http://localhost:5080/api/v1`.
3. Le port web est bien 8080 (seul autorisé par le profil `dev`, avec 3000 pour l'administration).
4. Onglet « Demandes » : « Bientôt disponible » est normal jusqu'au lot 6.

## P-07 : PHONE_NOT_VERIFIED à la connexion
**Cause** : le compte a été créé (`POST /api/v1/auth/register`) mais le code SMS n'a pas été saisi.
**Solution** : chercher dans la fenêtre de l'API la ligne `DEV SMS to ... (Verification): code 123456`,
puis `POST /api/v1/auth/verify-phone` avec `{"phone":"+242...","code":"123456"}`. Le code expire :
s'il est refusé, en redemander un avec `POST /api/v1/auth/resend-code` et `{"phone":"+242..."}`.
Ensuite la connexion répond 200 avec `accessToken`. Swagger : http://localhost:5080/swagger (guide, 2 bis).

## P-08 : « Trop de requêtes » (429) en essayant avec deux comptes
**Cause** : la connexion, les codes SMS et la création d'une commande partagent une limite par adresse
(5 par minute en production, AGENTS.md). Deux comptes sur le même poste l'atteignent vite.
**Solution** : attendre une minute. Le profil `dev` relève cette limite à 30 par minute
(`RateLimiting__Strict__PermitLimit`) ; si l'erreur revient, vérifier que l'API est bien lancée avec
`--launch-profile dev` (P-04).


## P-09 : le code de remise d'une livraison a changé, ou l'API refuse de démarrer (`Deliveries__CodeKey`)
**Cause** : le code de remise (lot 7) n'est pas stocké ; il est recalculé à partir d'une clé serveur.
Hors Production, cette clé est tirée au hasard à chaque démarrage de l'API : après un redémarrage, le
client voit un autre code. En Production, l'API refuse de démarrer sans `Deliveries__CodeKey`.
**Solution** : pendant un essai, ne pas redémarrer l'API entre « Afficher mon code de remise » et la
saisie du livreur, ou relire le code (il suffit de rouvrir la prestation). Pour un code stable, fixer
la clé dans `backend/.env` ou les secrets : `Deliveries__CodeKey=<base64 de 32 octets>` (en
PowerShell : `[Convert]::ToBase64String((1..32 | ForEach-Object { Get-Random -Maximum 256 }))`).

## P-10 : `docker compose up` à la racine échoue (port déjà pris ou mot de passe refusé)
**Cause** : la pile complète (lot 9) publie l'API sur 5080 et l'administration sur 3000 ; l'API du
profil `dev` ou `npm run dev` utilisent les mêmes ports. Un mot de passe changé dans `.env` après le
premier lancement est refusé : la base garde celui de sa création.
**Solution** : arrêter l'API `dev` et l'administration lancée à la main, ou changer `API_PORT` et
`ADMIN_PORT` dans `.env` (l'adresse de l'API de l'administration suit `API_PORT` à la construction :
relancer avec `--build`). Pour un nouveau mot de passe : `docker compose down -v` (efface la base de
la pile, pas celle du dossier `backend`), puis `docker compose up -d --build`.

## P-11 : Git refuse de changer de branche à cause de `pubspec.lock`
**Cause** : `flutter pub get` réécrit `apps/mobile/pubspec.lock` selon la version de Flutter du poste. Git
ne veut pas perdre cette modification, qui n'a pourtant aucune valeur : Flutter la refait.
**Solution** (à la racine du dépôt) :
```powershell
git restore apps/mobile/pubspec.lock
git switch <la branche>
```
Si Git cite un autre fichier que vous n'avez pas modifié vous-même, `git status` montre lequel ; ne pas
l'effacer sans l'avoir regardé.
