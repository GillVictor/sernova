# Plan de la tranche S1 : socle

Objectif : un backend démarrable, sécurisé, avec comptes, profils prestataires, référentiels, fichiers et administration de base. 35 points d'accès (EP-001 à EP-025, EP-082, EP-089 à EP-092, EP-115, EP-094, EP-095, EP-113, EP-114). Suivre l'ordre ci-dessous ; chaque tâche se termine par `dotnet test` vert et un commit.

## T0 Initialisation (EP-113)
Créer la solution : `dotnet new sln -n ServNova -o backend`, projet `ServNova.Api` (web API avec contrôleurs), `ServNova.SharedKernel`, un projet de bibliothèque par module sous `backend/src/Modules/`, projets de tests dans `backend/tests` (xUnit). Paquets : Npgsql.EntityFrameworkCore.PostgreSQL, FluentValidation, Serilog.AspNetCore, Microsoft.AspNetCore.Authentication.JwtBearer, Testcontainers.PostgreSql, Microsoft.AspNetCore.Mvc.Testing. Mettre en place : route `GET /api/v1/health`, middleware `problem+json` avec `code` et `traceId`, limitation de débit, OpenAPI, Serilog, CORS, lecture de la configuration par variables d'environnement.
Critères : `docker compose up -d` puis l'API démarre ; `/health` répond 200 ; la CI passe.

## T1 Noyau partagé et persistance
Objectif : ce que tous les modules partagent, sans règle métier. Décisions : D40 à D43. Projets : `ServNova.SharedKernel` (sans accès aux données) et un nouveau `ServNova.Platform` (persistance commune). Chaque point se termine par ses tests et un commit.

1. **Route de base.** Une convention applique le préfixe `api/v1` à tous les contrôleurs ; `HealthController` ne déclare plus que `[Route("health")]`. Le chemin des routes est alors celui du contrat.
2. **`Money`.** `readonly record struct Money(long Amount, string Currency)` ; devise de trois majuscules (ISO 4217) validée à la construction ; montant entier positif ou nul ; `Money.Zero(currency)`, addition, soustraction (résultat négatif refusé), comparaison, multiplication par un entier ; deux devises différentes dans une opération = exception de domaine. Aucun `decimal` ni `double` pour l'argent. Convertisseur JSON strict `{amount, currency}` (un `amount` à virgule ou en texte est refusé). Mapping EF en deux colonnes : `<nom>_amount bigint`, `<nom>_currency char(3)`.
3. **Temps.** `TimeProvider.System` enregistré ; toutes les dates sont des `DateTimeOffset` UTC ; aucun `DateTime.UtcNow` ni `DateTimeOffset.UtcNow` dans `src/` (un test d'architecture cherche ces textes). Tests avec `FakeTimeProvider`.
4. **Entité de base.** `Entity` : `Id` (UUID v7, `Guid.CreateVersion7(timeProvider.GetUtcNow())`), `CreatedAt`, `UpdatedAt`, remplis par un intercepteur EF au `SaveChanges` (pas de code répété dans les modules).
5. **Pagination par curseur.** `CursorPage<T>(Items, NextCursor)` ; curseur = base64url d'un JSON `{v:[valeurs de tri], id}` ; décodage strict : un curseur illisible donne 422 `VALIDATION_FAILED` (champ `cursor`, code `INVALID`) ; `limit` par défaut 20, de 1 à 100 (hors bornes : champ `limit`, code `OUT_OF_RANGE`) ; assistant EF « page par clé de tri + id » à ordre stable. Tests : ni doublon ni trou sur plusieurs pages, dernière page avec `nextCursor` nul, tri décroissant, ex æquo.
6. **Exceptions de domaine et codes.** `DomainException(code, fieldErrors?)` ; le statut HTTP vient du catalogue `ErrorCodes` (D42), repris de `docs/reference/error-codes.json` (85 codes). Un seul gestionnaire les convertit en problem+json (celui de S1-T0). Test d'alignement dans les deux sens (code et statut).
7. **Conventions EF.** Voir D40 : un schéma par module plus `platform`, un `DbContext` par module, `snake_case` par une convention du dépôt, `timestamptz`, textes `varchar(n)` aux longueurs du dictionnaire, énumérations en texte avec `CHECK`, `jsonb`. Noms de tables et colonnes de la tâche : `docs/reference/naming.md` (D41).
8. **Migrations.** Commande explicite pour appliquer (jamais au démarrage en production) ; option `Database__MigrateOnStart=true` pour le développement et les tests, refusée en Production. Migration initiale du schéma `platform`.
9. **Journal d'actions.** Interface `IActionLog.Write(action, objectType, objectId, details)` dans `SharedKernel`, implémentation dans `Platform` : table `platform.action_log` (acteur nul = système, `action` ≤ 60 caractères de la forme `domaine.verbe`, `object_type` ≤ 40, `object_id` ≤ 36, date, `details` `jsonb` ≤ 2000 caractères, `ip_address` ≤ 45). Ajout seul : aucune mise à jour ni suppression (droits SQL ou déclencheur, avec un test qui les refuse). `details` ne contient ni donnée personnelle ni secret : l'écriture refuse les clés `password`, `token`, `code`, `phone`, `email`. L'acteur vient de `ICurrentUser` (S1-T3) ; système jusqu'alors.
10. **Tests d'intégration PostgreSQL réel.** Fixture Testcontainers partagée (un conteneur par exécution), base jetable par classe de tests, schéma créé par les migrations ; catégorie `Integration`, ignorable en local sans Docker (`--filter Category!=Integration`) mais toujours exécutée en CI.
11. **Hygiène de build.** Chaque paquet est figé à sa première utilisation (D43) ; verrouillage NuGet (`RestorePackagesWithLockFile`) et `dotnet restore --locked-mode` en CI ; `global.json` ; actions GitHub épinglées par empreinte (OP-18).

Critères : migration initiale appliquée sur base neuve ; tests unitaires de `Money`, du curseur, de l'entité de base et de l'alignement des codes ; test d'intégration du journal d'actions (écriture réussie, mise à jour et suppression refusées) ; `dotnet build` sans avertissement ; la CI passe.

## T2 Pays et localités (EP-023, EP-092)
Objectif : référentiel géographique du pays de lancement. **Démarre après la réponse d'OP-41** (pays, devise). Noms : `docs/reference/naming.md`, section S1-T2 ; schéma `accounts`.

1. **Tables.** `accounts.countries` (code ISO sur deux lettres unique, nom, devise, indicatif téléphonique, actif) et `accounts.locations` (pays, ville, quartier facultatif, latitude, longitude, clé de ville). Latitude et longitude en `numeric(9,6)` avec contraintes de plage (−90 à 90, −180 à 180). Unicité (pays, ville, quartier) avec `NULLS NOT DISTINCT` (le quartier vide compte comme une valeur), voir OP-46 pour la clé normalisée.
2. **Clé de ville.** `city_key` calculée à l'écriture, jamais saisie : normalisation Unicode (NFD), retrait des accents, minuscules, retrait des tirets, des apostrophes et des espaces (`Pointe-Noire`, `Pointe Noire` et `pointe noire` donnent `pointenoire`). Fonction pure testée (accents, tirets, espaces, majuscules, chaîne vide refusée).
3. **Données de départ.** `docs/reference/seed/countries.csv` puis `docs/reference/seed/congo-localities.csv` (dix villes). Le chargeur est idempotent (rejouable sans doublon), transactionnel (tout ou rien) et refuse une ligne dont `coord_status` n'est pas `verifie` hors de l'environnement de développement (OP-45) ; les coordonnées sont à vérifier (GeoNames ou OpenStreetMap) avant le premier chargement hors développement. Un fichier de quartiers (`congo-districts.csv`) viendra plus tard, même format.
4. **EP-023, recherche de localités (public).** `countryCode` facultatif (absent : tous les pays actifs ; code d'un pays inactif ou inconnu : liste vide) ; `q` normalisé comme la clé de ville ; sans `q`, seules les villes (quartier vide) sont renvoyées, triées par nom ; avec `q`, villes et quartiers dont la clé de ville ou le quartier normalisé commence par `q` puis contient `q`, dans cet ordre de pertinence, puis par nom ; `limit` de 1 à 100, défaut 20 ; réponse `location[]` selon la feuille Schémas, sans coordonnées.
5. **EP-092, création (administration, `locations.manage`).** Pays actif existant, ville obligatoire, coordonnées dans les plages, doublon refusé (409 `DUPLICATE_LOCATION`) ; écrit `locations.create` dans le journal d'actions ; réponse 201 `location`. Aucune route de modification ni de suppression en V1.
6. **Tests.** Fonction de clé ; unicité avec quartier vide ; recherche (ordre de pertinence, pays inactif, `limit`) ; chargeur (rejouable, refus de `a verifier` hors développement) ; contrat de EP-023 et EP-092 contre `openapi.yaml`.

Critères : recherche par texte et pays ; doublon (pays, ville, quartier) refusé (`DUPLICATE_LOCATION`) y compris avec une graphie différente de la ville ; chargeur rejouable ; la CI passe.

## T3 Authentification (EP-001 à EP-008)
Tables Utilisateur, RefreshToken, CodeSms (OP-12, ajoutée au dictionnaire). Interface `ISmsSender` avec implémentation « console » en développement. Inscription, vérification du numéro, renvoi du code, connexion, rotation des jetons avec détection de réutilisation, déconnexion, réinitialisation du mot de passe. Limitation de débit stricte sur les routes de code.
Critères : un code ne sert qu'une fois, expire, et est limité en essais ; un compte suspendu ne se connecte pas (423) ; un jeton de renouvellement réutilisé révoque la famille ; le mot de passe n'apparaît dans aucune réponse ni aucun journal.

## T4 Compte et appareils (EP-009, EP-010, EP-012, EP-013)
Lecture et modification du compte, enregistrement et retrait des jetons de notification.
Critères : un utilisateur n'accède qu'à son compte ; e-mail déjà utilisé refusé (409).

## T5 Permissions et journal (EP-082)
Tables Permission, UtilisateurPermission, JournalAction. Politique d'autorisation par permission (10 codes du contrat). Premier administrateur créé par configuration ou commande, pas par une route.
Critères : sans la permission, 403 ; toute modification de permissions est journalisée ; `JournalAction` n'a ni mise à jour ni suppression.

## T6 Catégories et attributs (EP-021, EP-022, EP-089 à EP-091, EP-115)
Tables Categorie, DefinitionAttribut. Arbre en lecture publique (mis en cache), création et modification par un administrateur, famille héritée du parent. Données de départ : cinq familles racines (numérique, domicile, travaux, vente, livraison) et quelques sous-catégories.
Critères : une catégorie utilisée ne peut pas être supprimée (409) ; le nom est unique sous un même parent.

## T7 Fichiers (EP-024, EP-025)
Table Fichier. Interface `IFileStorage` (disque local en développement). Contrôle du type réel et de la taille, accès par lien signé de courte durée, servi par EP-114 (OP-13).
Critères : un type interdit renvoie 415, un fichier trop gros 413 ; un autre utilisateur n'obtient pas le lien (403).

## T8 Profil prestataire (EP-011, EP-014 à EP-020)
Tables ProfilPrestataire, ProfilCategorie, Verification. Activation de la capacité prestataire (1 à 5 domaines), modification du profil (règles de localisation et de couverture du dictionnaire), demande de vérification, profil public au niveau quartier, liste des avis (vide jusqu'à S5).
Critères : la localisation active pointe une adresse renseignée ; rayon obligatoire seulement en mode Rayon ; le domicile n'est jamais précis en public ; plus de cinq domaines refusé.

## T9 Paramètres (EP-094, EP-095)
Table ParametrePlateforme, données de départ du contrat (13 paramètres), accesseur typé avec cache invalidé à la modification, journalisation des changements.
Critères : une modification s'applique aux nouvelles opérations sans redéploiement.

## T10 Durcissement et recette
Test qui compare les routes exposées au contrat (EP de S1 tous présents, chemins identiques) ; tests de sécurité (accès à la ressource d'un autre, routes admin sans permission, limites de débit) ; collection de requêtes de démonstration ; README à jour ; étiquette `s1-done`.

## Scénarios de recette S1
S1-01 inscription, code, connexion. S1-02 réutilisation d'un jeton refusée. S1-03 compte suspendu refusé. S1-04 activation prestataire avec 1 à 5 domaines. S1-05 localisation active vide refusée. S1-06 profil public sans domicile précis. S1-07 catégories en arbre. S1-08 route admin sans permission refusée. S1-09 téléversement refusé (type, taille). S1-10 modification d'un paramètre journalisée.

## Ajustements du 2026-11-30 (architecte)
Issus de la vérification de S1-T0, de D33 à D45 et du contrat v0.2 (feuille Schémas). Une seule route ajoutée avant ces ajustements : EP-115 (D35).
- **T0 (reste à faire, à intégrer à T1 ou T10)** : adresse du client derrière un proxy (`ForwardedHeaders` avec la liste des proxys de confiance) sans quoi la limitation de débit voit une seule adresse ; HTTPS et HSTS ; en-têtes de sécurité de l'API (`X-Content-Type-Options`, `Referrer-Policy`) ; journaux sans les jetons de liens signés (voir T7).
- **T2** : les données de départ attendent OP-41 (pays de lancement) ; ne rien charger avant sa réponse. Correspondance des noms : `docs/reference/naming.md`.
- **T3** : réponses d'EP-002, 004, 005 : `tokenPair` (avec `expiresIn`) ; variante web par cookie (OP-30, D32) ; EP-006 avec le seul jeton de rafraîchissement (OP-33a) ; téléphone au format E.164 (OP-33c) ; limites par numéro (OP-38).
- **T4** : EP-009 renvoie `{user, capacities, providerStatus, permissions[]}` (D33) : `permissions` vide jusqu'à T5, `providerStatus` nul jusqu'à T8.
- **T6** : EP-021 (public, actives, mis en cache) et EP-115 (administration, toutes, sans cache) ; `options` en texte séparé par des virgules (D34) ; règles de D44 (catégorie utilisée, parent inactif, caractéristiques d'une catégorie inactive) et codes de champ de D45 ; données de départ : attribut « Délai » sur les catégories de services (OP-23) ; catégories de départ alignées sur les maquettes après OP-41.
- **T7** : le journal des requêtes masque le jeton de `/files/content/{token}` (EP-114) ; liste blanche de types et taille maximale du contrat.
- **T8** : `completionRate` (prestations achevées) et `profileCompleteness` (complétude) sont deux valeurs dérivées distinctes (OP-24) ; photo de profil selon OP-39.
- **T10** : test des routes exposées contre `docs/reference/openapi.yaml` (115 opérations, chemins et méthodes identiques, routes littérales avant les routes à paramètre) ; tout code d'erreur renvoyé figure dans `error-codes.json`.
