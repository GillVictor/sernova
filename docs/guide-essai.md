# Guide d'essai local (backend, administration web, application mobile)

Ce guide lance toute la plateforme sur un poste de développement (Windows, macOS ou Linux), sans
fournisseur SMS réel : les codes s'affichent dans le journal de l'API (D48).

## Prérequis
- La bonne branche : tant que la PR #23 n'est pas fusionnée, `git fetch` puis `git checkout feat/lot2-offers-notifications`.
- SDK .NET 10, Docker Desktop, Node 22 ou plus récent, Flutter (canal stable) et Chrome.
- Pour un téléphone Android : le câble USB, le mode développeur et `adb` (fourni avec Android Studio).

## 1. Base de données et API
Le plus simple (Windows, dans le dossier `backend`, Docker Desktop lancé) :
`powershell -ExecutionPolicy Bypass -File scripts\dev.ps1` fait toutes les étapes ci-dessous
(voir la [fiche de dépannage](depannage.md)). Pas à pas, Windows (PowerShell), dans le dossier `backend` :
```powershell
Copy-Item .env.example .env
notepad .env                           # remplacer change-me-locally par un mot de passe, ex. servnova-dev, puis enregistrer
docker compose up -d                   # PostgreSQL 17 sur 127.0.0.1:5432 (Docker Desktop doit être lancé)
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=servnova;Username=servnova;Password=servnova-dev" --project src/ServNova.Api
dotnet run --project src/ServNova.Api --launch-profile dev
```
macOS ou Linux : `cp .env.example .env` à la place de `Copy-Item`, le reste est identique.
Le mot de passe doit être le même dans `.env` et dans la commande `user-secrets`. Sans `.env`, Docker
répond « required variable POSTGRES_PASSWORD is missing a value ».
En cas d'erreur, voir la fiche [Résolution des problèmes](depannage.md).

Le profil `dev` (`src/ServNova.Api/Properties/launchSettings.json`) démarre l'API sur
`http://localhost:5080` en Development, applique les migrations, charge les données de départ (Congo,
localités, catégories, permissions, paramètres) et autorise l'administration (port 3000) et
l'application web (port 8080). Vérifier : http://localhost:5080/api/v1/health répond `{"status":"ok"}`.

## 1 bis. Comptes de démonstration (déjà créés)
Le profil `dev` charge aussi un jeu de démonstration (`Seed__Demo=true`, D74), sans rien effacer : il
ajoute seulement ce qui manque, à chaque démarrage. Téléphone vérifié, aucun code SMS à saisir.

| Rôle | Numéro (à saisir dans l'application) | Mot de passe |
|---|---|---|
| Prestataire « Démo Plomberie » | `06 000 0001` (+242060000001) | `Marly-Demo-2026!` |
| Client « Client Démo » | `06 000 0002` (+242060000002) | `Client-Demo-2026!` |
| Administrateur (toutes les permissions) | `06 000 0003` (+242060000003) | `Admin-Demo-2026!` |
| Prestataire au Cameroun « Démo Électricité Akwa » (Douala, Akwa) | `690 000 001` (+237690000001) | `Marly-Demo-2026!` |
| Client au Cameroun « Client Douala » | `690 000 002` (+237690000002) | `Client-Demo-2026!` |
| Livreur « Livreur Démo » (Brazzaville, toute la ville) | `06 000 0004` (+242060000004) | `Livreur-Demo-2026!` |

Le prestataire travaille à Brazzaville (Plomberie, Électricité, Vide-grenier), a trois offres publiées
(« Réparation de fuite d'eau », 15 000 FCFA ; « Installation de prise ou d'interrupteur », 5 000 FCFA
de l'heure ; « Vaisselle et ustensiles », une vente avec trois articles, livrable par ServNova),
un numéro MTN Mobile Money (`+242 06 123 45 41`) et des créneaux libres sur les cinq prochains jours.
Sans le profil `dev`, la même chose se lance à la main (API arrêtée) :
`dotnet run --project src/ServNova.Api -- db:demo`. Ces mots de passe sont publics : jamais en
production (l'API refuse `Seed__Demo` et `db:demo` en Production).

### Essayer les quartiers et le Cameroun (D92)
1. Client au Cameroun : Accueil, « Localité », Douala, puis « Bonapriso ». L'électricien d'Akwa apparaît, à 3 km. Avec
   « Bonaberi », il disparaît : sa couverture est « Quartier » (son quartier et ses voisins, à moins de 3 km).
2. « Voir la carte » s'ouvre sur le quartier choisi ; la commande et la demande le proposent déjà.
3. Prestataire au Cameroun : Compte, « Ma couverture » et opérateurs MTN et Orange.
4. Client du Congo : les villes et les quartiers sont ceux du Congo, aucune offre du Cameroun ne s'affiche.
Une base déjà créée se met à jour seule au démarrage du profil `dev`. Sinon, API arrêtée :
`dotnet run --project src/ServNova.Api -- db:migrate`, puis la même commande avec `db:seed`.

## 1 ter. Essayer les quatre nouveautés d'un coup (branche d'essai)
La branche `claude/project-thread-h0kgxp` réunit la messagerie (D89), le suivi du livreur (D90), le devis (D91), les
quartiers et le Cameroun (D92). Une seule vente les montre presque toutes, avec trois fenêtres (client, prestataire, livreur) :
1. Client : commander « Vaisselle et ustensiles » avec « Livraison ServNova », en choisissant Brazzaville puis un quartier.
2. Prestataire : « Accepter » avec un prix, un ou deux articles de devis et un acompte (section « Devis des outils et matériaux »).
3. Client : lire le devis, valider, régler l'acompte ; prestataire : confirmer. Chacun écrit dans « Discussion ».
4. Prestataire : « + Envoyer un devis complémentaire » ; client : accepter ou refuser.
5. Prestataire : démarrer, puis « Déclarer l'article prêt ». Livreur : prendre la livraison, « Partager ma position ».
6. Client : « Suivre le livreur en direct ».
7. Pour finir, se connecter avec le client du Cameroun : Douala, « Bonapriso », puis « Bonaberi » (section 1 bis).

## 2. Créer un compte et le rendre administrateur
1. Créer un compte dans l'application mobile (étape 4) ou avec la requête EP-001.
2. Le code SMS apparaît dans la fenêtre de l'API : `DEV SMS to *********0001 (Verification): code 428775`.
3. Saisir ce code dans l'application.
4. Donner les droits d'administration (API arrêtée ou dans une autre fenêtre) :
```
dotnet run --project src/ServNova.Api -- admin:grant +242061234567 categories.manage offers.review users.manage settings.manage permissions.manage
```

## 2 bis. Essayer l'API avec Swagger (le plus simple)
API lancée avec le profil `dev`, ouvrir http://localhost:5080/swagger (développement seulement, D71).
1. Ouvrir `POST /api/v1/auth/login`, « Try it out », saisir le numéro et le mot de passe, « Execute ».
   Un compte qui vient d'être créé doit d'abord passer par `POST /api/v1/auth/verify-phone` (sinon
   403 `PHONE_NOT_VERIFIED`) avec le code affiché dans la fenêtre de l'API.
2. Copier la valeur de `accessToken` (sans les guillemets), cliquer sur « Authorize » en haut, la coller, « Authorize ».
3. Toutes les routes protégées partent alors avec le jeton. Il dure 15 minutes : recommencer en cas de 401.

## 2 ter. Essayer l'API avec Postman
1. Import, Link : `http://localhost:5080/openapi/v1.json` (routes réellement codées).
2. Sur la collection, onglet Variables : `baseUrl` = `http://localhost:5080`. Onglet Authorization :
   type Bearer Token, Token = `{{token}}`. Chaque requête protégée garde « Inherit auth from parent ».
3. `POST /api/v1/auth/register`, corps JSON :
   `{"phone":"+242061234567","password":"Servnova-Essai-2026","displayName":"Marly Test","language":"fr","countryCode":"CG"}`
   (mot de passe de 10 caractères au moins ; réponse 201, le code s'affiche dans la fenêtre de l'API).
4. `POST /api/v1/auth/verify-phone` : `{"phone":"+242061234567","code":"428775"}`. Réponse : `accessToken`.
5. Ensuite, se connecter avec `POST /api/v1/auth/login` : `{"phone":"+242061234567","password":"Servnova-Essai-2026"}`.
   Pour enregistrer le jeton tout seul, onglet Scripts, « Post-response » de cette requête :
   `pm.collectionVariables.set("token", pm.response.json().accessToken);`
6. Le jeton dure 15 minutes : relancer la connexion quand une route répond 401. Les routes de connexion
   et d'inscription sont limitées à 5 appels par minute (429 sinon : attendre une minute).

## 3. Administration web
```
cd apps/admin-web
npm install
$env:NEXT_PUBLIC_API_BASE_URL="http://localhost:5080/api/v1"   # PowerShell (bash : export NEXT_PUBLIC_API_BASE_URL=...)
npm run dev                                                      # http://localhost:3000
```
Se connecter avec le compte administrateur de démonstration (`+242060000003`, `Admin-Demo-2026!`).
Le menu de gauche ne montre que les rubriques de vos permissions (le compte de démonstration les a toutes).
- Tableau de bord : ce qui attend une action (vérifications, offres, litiges ouverts, prestations contestées).
- Vérifications : sur le téléphone, le prestataire envoie une pièce (« Vérifier ma pièce d'identité »
  dans son profil). Dans l'administration : « Ouvrir la pièce », puis « Valider » (niveau N2, ou N3 pour
  l'activité) ou « Refuser » avec un motif. Le prestataire reçoit une notification.
- Litiges : remplace le passage par Swagger du lot 5. « Voir le détail » (preuves), « Prendre en charge »,
  puis choisir la décision, écrire le motif et « Rendre la décision ».
- Prestations : filtrer par statut (ex. Contestée) ou par référence ; « Voir le détail » montre
  conditions, règlements et historique.
- Utilisateurs : rechercher (nom, numéro, e-mail), « Suspendre » avec un motif (déconnecte partout),
  « Réactiver », « Modifier les permissions » (on ne peut pas retirer la dernière personne qui gère
  les permissions).
- Commissions, Paramètres (« Modifier » une valeur, écrite au journal), Journal (filtres par action,
  type d'objet et période ; « Afficher la suite »).
- Catégories et Offres à valider : comme au lot 2.
Les jetons restent en mémoire : recharger la page demande une nouvelle connexion (OP-15).

## 4. Application mobile
Dans le navigateur :
```
cd apps/mobile
flutter pub get
flutter run -d chrome --web-port 8080 --dart-define=API_BASE_URL=http://localhost:5080/api/v1
```
Sur un téléphone Android branché en USB (débogage USB activé) :
```
adb reverse tcp:5080 tcp:5080
flutter run --dart-define=API_BASE_URL=http://localhost:5080/api/v1
```
Sur l'émulateur Android : `--dart-define=API_BASE_URL=http://10.0.2.2:5080/api/v1`.
Le HTTP n'est accepté que pour l'API locale et en mode debug ; une version release exige HTTPS.

À essayer : créer un compte (un numéro du Congo s'écrit sans indicatif : `06 123 45 67`), saisir le
code SMS, se déconnecter et se reconnecter, mot de passe oublié, « Devenir prestataire » (nom commercial,
localité, 1 à 3 services), puis dans l'espace prestataire : modifier le profil, changer les services,
demander une vérification d'identité avec une photo ou un PDF.

Offres (lot 2), dans l'espace prestataire : « Mes offres », « Nouvelle offre » (service à prix fixe,
horaire ou sur devis ; ou vente d'un bien avec ses articles et ses modes de remise), publier,
désactiver, republier. Côté client : l'accueil liste les offres publiées, la fiche s'ouvre avec le
prestataire et « Voir le profil ». Si le prestataire couvre tout le pays, l'offre passe « En
vérification » : l'administrateur la valide ou la refuse (avec un motif) dans « Valider les offres »
de l'administration web, et le prestataire voit le motif dans « Mes offres ».
Notifications : la cloche et le bloc du tableau de bord lisent la vraie API (vides pour l'instant).

Voie A (lot 3), avec deux comptes : les comptes de démonstration Prestataire et Client (section
1 bis), chacun dans sa fenêtre (par exemple une fenêtre normale et une fenêtre de navigation privée) :
1. Client : ouvrir une offre, « Commander cette offre », remplir l'adresse et la localité (service à
   domicile) ou choisir les articles et le mode de remise (vente), puis « Envoyer la commande ».
2. Prestataire : la commande apparaît dans « Commandes à traiter » du tableau de bord et dans l'onglet
   Commandes. L'adresse précise n'est pas visible avant l'acceptation. « Accepter » : prix, acompte
   (facultatif), délai, date de début, ce qui est convenu. Ou « Refuser » avec un motif.
3. Client : onglet Commandes, « Prestations », ouvrir la prestation et « Valider les conditions ».
4. Prestataire : « Démarrer la prestation » (à partir de la date de début), « Ajouter un justificatif »
   (un lien https ou un fichier), puis « Déclarer la prestation terminée ».
5. Client : « Valider la prestation ». L'historique montre chaque étape, avec qui l'a faite.
À noter : la « Livraison ServNova » est affichée mais pas encore proposée (lot 7) ; D72.

Reprise après révocation (D75) : une prestation révoquée reste révoquée, on la reprend par une
nouvelle commande.
1. Client : révoquer une prestation planifiée (motif obligatoire).
2. Prestataire : ouvrir la prestation, « Proposer de reprendre » (une seule fois ; absent si c'est le
   prestataire qui a révoqué). Le client reçoit une notification.
3. Client : ouvrir la prestation, « Commander à nouveau ». Le formulaire reprend l'ancienne commande ;
   choisir une nouvelle date et envoyer. Le prestataire voit « Reprise » sur la commande et l'accepte
   comme d'habitude.

Photos des articles (D75) : prestataire, « Mes offres », « Vaisselle et ustensiles », « Articles »,
crayon d'un article, « Choisir une photo » (JPG ou PNG), « Enregistrer ». Côté client, la fiche de
l'offre montre une galerie : chaque photo porte le nom de l'article, son prix et « Disponible » ou
« Indisponible » ; la liste des offres prend la première photo comme vignette.

### Règlement direct et commission (lot 4)
Le règlement se fait entre le client et le prestataire : ServNova ne reçoit pas l'argent, il note
la déclaration du client et la confirmation du prestataire (D53, D73).
1. Prestataire : onglet Compte, champ « Mobile Money pour être payé » : choisir MTN ou Airtel,
   saisir le numéro (`+242 06 123 45 67`), « Enregistrer ».
2. Faire une commande puis l'accepter avec un acompte (par exemple 5 000 FCFA sur 15 000).
   Client : valider les conditions. La prestation montre « Règlements : Acompte, Attendu ».
3. Client : toucher l'acompte. L'écran « Régler le prestataire » (maquette D20) montre le numéro
   complet du prestataire tant que le paiement est dû. Choisir le moyen, « J'ai payé ».
4. Prestataire : ouvrir la prestation, toucher l'acompte : « Je confirme avoir reçu » (D21) ou
   « Je n'ai rien reçu » (le client peut alors déclarer à nouveau). Après confirmation, l'écran
   « Commission » (D23) montre le calcul : les deux premières opérations sont exonérées.
5. Le démarrage est possible une fois l'acompte confirmé ; à la validation, le solde est attendu.
6. Troisième opération confirmée : la commission (5 %) est due. Sans mandat approuvé, le
   prestataire ne peut plus accepter de commande (COMMISSION_UNPAID). Tableau de bord, carte
   « Commissions », puis « Demander le mandat ». L'opérateur est simulé : le mandat est approuvé
   dans la minute, puis la commission est prélevée (« Réglée »). Pour la démonstration, un numéro
   de mandat finissant par 99 est refusé, et un numéro finissant par 98 voit ses prélèvements
   échouer (nouvelle tentative 24 h après, blocage après 7 jours).

### Devis des outils et matériaux (D91)
1. Client : commander « Réparation de fuite d'eau ». Prestataire : ouvrir la commande, « Accepter ».
   Saisir le prix (15 000) et l'acompte (8 000), puis « + Ajouter un article » : Joint, 2 à 1 500 ;
   Siphon en PVC, 1 à 4 000. Le total est de 7 000 : l'acompte de 8 000 est refusé, 7 000 passe.
2. Client : les conditions montrent les articles et leur prix avant « Valider les conditions ».
   Sans devis, l'acompte reste possible et le client lit « Aucun devis ne détaille cet acompte ».
3. Même liste dans « Faire une proposition » (voie B) : le client la lit avant de « Retenir ».
4. Prestation planifiée ou en cours. Prestataire : « + Envoyer un devis complémentaire », le motif et
   les articles. Client : « Accepter » (un règlement « Devis complémentaire » s'ajoute, le prix convenu ne change
   pas) ou « Refuser » (rien n'est dû).

### Clôture : contestation, décision, évaluations (lot 5)
Partir d'une prestation « Terminée » (étapes 1 à 4 de la voie A).
1. Client : ouvrir la prestation. En bas, « Contester » à côté de « Valider la prestation »
   (maquette D27). Choisir un motif, décrire le problème, « Joindre une preuve » (photo ou PDF),
   « Ouvrir le litige ». La prestation passe « Contestée » : la validation automatique est suspendue.
   Pendant l'exécution (« En cours »), chaque partie peut aussi contester depuis la carte « Un problème ? ».
2. Prestataire : il reçoit une notification ; la carte « Litige » montre le motif, l'exposé et les
   preuves. « Ajouter une preuve » (fichier ou lien https).
3. Administrateur, dans l'administration web (section 3) : « Litiges », « Prendre en charge », puis la
   décision et son motif (ou dans Swagger : `POST /api/v1/admin/disputes/{id}/take` puis `/decide`). Décisions possibles : `ClasseSansSuite`,
   `Avertissement`, `CorrectionAvis`, `Suspension` (suspend le compte de la partie visée) et
   `RevocationPrestation` (révoque la prestation) ; toutes les autres valident la prestation.
4. Les deux parties voient la décision et son motif dans la carte « Litige ». Aucun argent ne bouge.
5. Évaluations (D26) : une fois la prestation « Validée », chaque partie voit « Évaluer … » :
   1 à 5 étoiles et un avis, une seule fois, pendant 7 jours. La note du prestataire apparaît sur
   la fiche de l'offre et sur son profil public (« Voir le profil »), avec l'avis du client.
6. Validation automatique : une prestation « Terminée » non contestée passe « Validée » 72 h plus
   tard (paramètre `fenetreContestation`, modifiable par `PATCH /api/v1/admin/parameters/fenetreContestation`
   pour l'essayer plus vite, par exemple `{"value":"1"}` pour une heure ; cela vaut pour les
   prestations terminées ensuite).

### Voie B : demande et propositions privées (lot 6)
Le jeu de démonstration contient déjà une demande ouverte du client (« Chauffe-eau qui ne chauffe
plus », Plomberie, Brazzaville), visible par le prestataire de démonstration.
1. Prestataire (06 000 0001) : « Passer en mode Prestataire », onglet « Demandes », sous-onglet
   « Pour moi ». Ouvrir la demande : le client reste anonyme. « Faire une proposition » : prix,
   acompte facultatif (inférieur au prix), délai, date de début facultative, conditions. Envoyer.
   La proposition se modifie ou se retire tant que le client n'a pas choisi (un prestataire ne
   répond qu'une fois, même après un retrait).
2. Client (06 000 0002) : onglet « Demandes ». Ouvrir la demande : les propositions reçues, triées
   par prix ou par note, avec la carte publique du prestataire. « Refuser » (avec un motif) ou
   « Retenir » : la prestation s'ouvre directement « Planifiée » avec ces conditions ; s'il y a un
   acompte, il est attendu (même suite que la voie A, étape 3 et suivantes). Les autres propositions
   ne sont pas retenues et leurs auteurs sont prévenus.
3. Publier une demande : « Publier une demande », choisir le service (sous-catégorie), la ville ou
   « À distance », un titre, une description, une date souhaitée et un budget facultatifs. Le
   message dit à combien de prestataires elle a été envoyée. Elle reste ouverte 72 h
   (`dureeDemande`), « Prolonger de 24 h » ou « Fermer la demande ».
4. Si la prestation issue d'une proposition est révoquée avant son début, la demande rouvre et
   les autres propositions redeviennent actives.

### Livraison par ServNova (lot 7)
Trois comptes : le client (06 000 0002), le prestataire vendeur (06 000 0001), le livreur
(06 000 0004). Le plus simple est d'ouvrir l'application web dans deux ou trois fenêtres (une
fenêtre privée par compte).
1. Client : ouvrir « Vaisselle et ustensiles », « Commander », ajouter des articles, choisir
   « Livraison ServNova » (frais forfaitaires de 1 500 FCFA, paramètre `fraisLivraisonParVille`),
   l'adresse et la localité (Brazzaville). Envoyer.
2. Prestataire : « Passer en mode Prestataire », « Commandes », accepter avec un prix. Client :
   valider les conditions. Prestataire : « Démarrer ». Puis, sur la prestation, carte « Livraison
   ServNova » : « Déclarer l'article prêt », point de retrait facultatif, « Prévenir les livreurs ».
3. Livreur : « Passer en mode Livreur », onglet « À livrer » : la livraison montre le retrait et la
   ville d'arrivée (l'adresse exacte seulement après l'avoir prise). « Prendre la livraison »,
   « J'ai récupéré l'article », « Je suis arrivé chez le client ».
4. Client : sur la prestation, « Afficher mon code de remise » (6 chiffres).
5. Livreur : « Saisir le code du client ». Un mauvais code enlève un essai (5 au plus,
   `essaisCodeRemise`). Le bon code confirme la remise ; le paiement des frais (1 500 FCFA, en
   espèces) apparaît « Attendu ». Client : « Régler le livreur », « J'ai payé ». Livreur : confirmer
   la réception.
6. Prestataire : la vente peut maintenant être déclarée terminée (justificatif demandé, comme
   avant).
#### Suivre le livreur en direct (D90)
Le plus parlant : le livreur sur un téléphone, le client sur l'ordinateur (ou deux fenêtres, dont une
privée).
1. Livreur : après « Prendre la livraison », carte « Position en direct », « Partager ma position »,
   puis autoriser la localisation. La carte affiche « Position envoyée il y a … s ».
2. Client : prestation, carte « Livraison ServNova », « Suivre le livreur en direct ». La carte se met à
   jour toutes les 10 secondes (paramètre `intervallePositionLivreur`) et affiche l'âge de la position.
3. Vendeur : même bouton, mais seulement jusqu'au ramassage (la suite mène chez le client).
4. Livreur : « Arrêter le partage » (le client lit « Le livreur ne partage pas sa position »), ou
   « Je suis arrivé chez le client » : le suivi se termine et la position est effacée.
Sans se déplacer, dans Chrome : F12, menu « ⋮ », « Plus d'outils », « Capteurs », « Emplacement », puis
saisir par exemple -4.2610 et 15.2840, et changer ces valeurs. Dans un navigateur, la localisation
exige `localhost` ou HTTPS.

Tout compte peut devenir livreur : onglet « Compte », « Activer le mode livreur », localité de base
et zone. Sans livreur, la livraison expire après `delaiLivraisonSansPreneur` heures ; le vendeur
peut « Relancer la recherche d'un livreur ».

### Messagerie d'une prestation (D89)
Deux fenêtres : le client (06 000 0002) et le prestataire (06 000 0001), avec une prestation en commun
(voie A, étapes 1 et 2 ; la discussion s'ouvre dès que la commande est acceptée).
1. Client : ouvrir la prestation, carte « Discussion », écrire un message, « Envoyer ».
2. Prestataire : une notification arrive ; dans « Commandes », « Prestations », la ligne porte le
   nombre de messages non lus. Ouvrir la prestation, « Discussion », répondre.
3. Laisser les deux fenêtres ouvertes : un message apparaît chez l'autre en cinq secondes au plus, et
   « Lu » s'affiche sous le dernier message lu.
4. Client : contester la prestation (« En cours » ou « Terminée »). La discussion reste lisible mais
   se ferme. Elle se ferme aussi quand la prestation est validée ou révoquée.
5. Administrateur (section 3) : « Litiges », « Voir le détail », « Lire leurs messages ». Chaque
   lecture est inscrite au Journal (`messages.read`) ; après la décision, il n'y a plus accès.

### Carte des prestataires (lot 9)
Client (06 000 0002) : dans la recherche, bouton « Voir la carte ». Chaque pastille ronde compte
les prestataires d'un quartier (ou d'une ville) ; toucher une pastille ouvre la carte du
prestataire, puis « Voir le profil et les offres ». La carte montre le quartier, jamais l'adresse
ni la position exacte (D80). Le fond de carte vient d'OpenStreetMap : il faut Internet.

## 5. Toute la plateforme dans Docker (lot 9)
Sans installer .NET ni Node, avec Docker Desktop seulement. À la racine du dépôt, en PowerShell :
```powershell
Copy-Item .env.example .env
notepad .env                           # choisir POSTGRES_PASSWORD, enregistrer
docker compose up -d --build           # première fois : quelques minutes
```
Puis : API http://localhost:5080/api/v1/health, administration http://localhost:3000 (compte admin
06 000 0003). L'application mobile se lance comme en section 4, avec la même adresse d'API. Les comptes
de démonstration sont chargés (`SEED_DEMO=true`). Pas de Swagger dans ce mode (Staging) ; les codes
SMS sont dans `docker compose logs api`. Arrêter : `docker compose down` ; tout effacer, base comprise :
`docker compose down -v`. Ce mode ne doit pas tourner en même temps que l'API du profil `dev` (même
port 5080).

Test de charge (Node 22, la pile Docker lancée) : `node backend/tests/Load/search-load.mjs` (voir
`backend/tests/Load/README.md`). Résultats de référence : `docs/recette.md`.

## Ce qui est vérifié automatiquement
- Backend : `cd backend && dotnet test` (Docker requis) ; les tests d'acceptation seuls :
  `dotnet test tests/Integration --filter AcceptanceTests`.
- Administration : `cd apps/admin-web && npm run typecheck && npm test`.
- Mobile : `cd apps/mobile && flutter analyze && flutter test` ; contre une API qui tourne :
  `LIVE_API_BASE_URL=http://localhost:5080/api/v1 LIVE_PHONE=+242... LIVE_PASSWORD=... flutter test test/live`.
