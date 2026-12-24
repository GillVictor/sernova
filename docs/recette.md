# Recette de la version 1 (lot 9)

Ce document consigne la vérification de ServNova face aux critères de réussite du mémoire (chapitre 1,
Tableau 14 ; chapitre 4, § 6 et Tableau 30) et propose les valeurs des Tableaux 32 et 33 du chapitre 5.
Les résultats sont obtenus **en environnement de test** et n'ont pas valeur de garantie en production.

- Date : 20 décembre 2026. Branche `feat/lot9-recette`.
- Environnement : conteneur Linux (4 cœurs virtuels partagés), Docker, PostgreSQL 17, .NET 10, Node 22,
  Flutter 3.50. Plateforme complète lancée par `docker-compose.yml` (base, API, administration).
- Rejouer : `cd backend && dotnet test` (dont les tests d'acceptation), puis le test de charge
  (`backend/tests/Load/README.md`).

## 1. Tests d'acceptation AT-01 à AT-13

Le mémoire nomme les scénarios sans les détailler ; ils sont définis ici à partir des exigences du
Tableau 11 et des critères du Tableau 14. Chacun rejoue un parcours de bout en bout par l'API HTTP, sur
une base neuve migrée et chargée, avec une horloge que le test avance (délais de 48 h, 72 h…). Code :
`backend/tests/Integration/Api/AcceptanceTests.cs` (une méthode par scénario, nommée `ATxx_…`).

| N° | Scénario | Famille pilote ou critère | Résultat |
|---|---|---|---|
| AT-01 | Inscription, téléphone vérifié, profil prestataire avec 3 services au plus (4 refusés), mode de paiement préféré ; numéro déjà utilisé et mauvais mot de passe refusés | Comptes (F01, F02) | Réussi |
| AT-02 | Offre invalide refusée (prix manquant, service non déclaré), offre publiée puis trouvée par service et localité ; hors couverture, rien | Catalogue (F03, F05, F06) | Réussi |
| AT-03 | Carte : un marqueur par prestataire ayant une offre valable, au point de sa localité ; filtre par catégorie ; bbox invalide refusée ; profil public sans téléphone ni adresse | Carte (F19) | Réussi |
| AT-04 | Voie A complète : commande, acceptation avec conditions, validation, exécution avec justificatif, validation, règlement déclaré puis confirmé, commission 5 % exonérée, évaluations croisées, historique des 7 étapes | Travaux (Plomberie) | Réussi |
| AT-05 | Offre à distance sans adresse, mode prévu repris du mode préféré, validation automatique après 72 h, règlement Mobile Money (mode effectif à la confirmation) | Numérique (création de sites) | Réussi |
| AT-06 | Vente d'articles livrée par un livreur : article prêt, prise en charge, ramassage, remise confirmée par le code du client, frais de livraison réglés au livreur, solde au vendeur | Vente (vide-grenier), F29 | Réussi |
| AT-07 | Voie B : la demande ne parvient qu'aux prestataires du service qui couvrent le lieu ; propositions privées ; la proposition choisie ouvre une prestation planifiée avec acompte | Domicile (ménage), F07 à F09 | Réussi |
| AT-08 | Commande sans réponse expirée après 48 h ; conditions refusées avec motif : prestation révoquée | Accord (Tableau 11) | Réussi |
| AT-09 | Créneaux qui se chevauchent refusés ; deux prestations sur un même créneau : la seconde validation et une nouvelle acceptation sont refusées (`SLOT_TAKEN`), une seule prestation planifiée | Agenda | Réussi |
| AT-10 | Transitions sautées ou faites par le mauvais acteur refusées ; ressources d'un tiers introuvables (404) ; sans session 401 ; 8 rubriques d'administration refusées sans permission | Règles de statut, contrôle d'accès | Réussi |
| AT-11 | Le payeur ne confirme jamais ; « rien reçu » remet le paiement en contestation ; le démarrage attend l'acompte confirmé par le bénéficiaire | Paiement | Réussi |
| AT-12 | Deux opérations exonérées, la troisième due ; acceptation bloquée sans mandat ; mandat refusé : toujours bloqué ; mandat approuvé : un seul prélèvement réussi malgré quatre passages des tâches, déblocage | Commission | Réussi |
| AT-13 | Avis avant validation refusé ; contestation avec photo, prise en charge et décision de l'administrateur (journalisée) ; un seul avis par partie | Évaluation, litiges (F20 à F24) | Réussi |

Bilan : **13 sur 13 exécutés et réussis** ; 4 familles pilotes sur 4 couvertes de bout en bout
(Numérique, Domicile, Travaux, Vente). Ensemble des tests backend au même moment : 140 unitaires,
30 API, 126 d'intégration ; administration 88 ; application mobile 481.

## 2. Test de charge

Critère : recherche (EP-035) et fiche d'une offre (EP-037) en 2 s au plus pour 95 % des requêtes avec
50 utilisateurs simulés. Script : `backend/tests/Load/search-load.mjs` ; chaque utilisateur enchaîne une
recherche tirée au hasard (texte, catégorie, ville, tri) puis la fiche d'une offre trouvée, avec une
pause de 0,5 à 1,5 s. Données brutes : `docs/recette/charge-2026-12-20.json`.

| Passage | Catalogue | Requêtes (60 s) | Débit | Erreurs | Médiane | 95 % | 99 % | Max |
|---|---|---|---|---|---|---|---|---|
| 1 | 150 offres | 5 151 | 86 req/s | 0 | 8 ms | 17 ms | 182 ms | 414 ms |
| 2 | 1 000 offres | 5 171 | 86 req/s | 0 | 9 ms | 16 ms | 75 ms | 153 ms |

Critère atteint avec une large marge (95 % sous 17 ms pour 2 000 ms exigées). Limite : l'outil de charge
et la plateforme tournaient sur la même machine, sans réseau mobile entre eux ; le temps vu par un
téléphone ajoute la latence du réseau.

## 3. Revue OWASP Top 10

Catégories de l'édition 2021, celles du Tableau 30 du mémoire. Chaque catégorie a été examinée sur le
code et vérifiée par un test ou une commande.

| Catégorie | Mesure en place | Vérification | Constat |
|---|---|---|---|
| A01 Contrôle d'accès défaillant | Permission par route (`RequirePermission`), propriété de la ressource vérifiée dans chaque gestionnaire ; ressource d'un tiers en 404 | AT-10, tests d'intégration de chaque lot (accès d'un tiers, rôle absent) | Conforme |
| A02 Défaillances cryptographiques | Mots de passe PBKDF2-SHA512 210 000 itérations (D46) ; jetons signés HMAC, clé obligatoire en production ; codes SMS et codes de remise jamais stockés en clair (poivre, HMAC) ; liens de fichiers signés et courts | Tests d'authentification, `DeliveryTests` (code absent de la base) | Conforme. Le chiffrement du transport (HTTPS) dépend du proxy de terminaison du déploiement, non mis en place en V1 ; l'administration refuse une API en http hors de la machine locale |
| A03 Injection | Requêtes paramétrées EF Core ; une seule requête SQL écrite à la main (nom de séquence constant du code) ; validation FluentValidation à la frontière | Revue du code (`SqlQueryRaw` unique), tests de validation | Conforme |
| A04 Conception non sécurisée | Machine à états centralisée, conditions figées, idempotence des créations, verrou optimiste (`If-Match`) | AT-09, AT-10, tests d'idempotence et de version | Conforme |
| A05 Mauvaise configuration | Configuration par variables d'environnement, refus au démarrage d'une configuration dangereuse en production (clés, données de démo, SMS en journal) ; Swagger en développement seulement ; CORS par liste blanche | `SecurityHeadersTests`, `CorsTests`, `OpenApiTests` | **Corrigé** : l'API n'envoyait aucun en-tête de sécurité et annonçait `Server: Kestrel` ; ajout de `nosniff`, `X-Frame-Options`, `Referrer-Policy` et d'une CSP fermée, bannière retirée (D82) |
| A06 Composants vulnérables | Versions centralisées (`Directory.Packages.props`), verrous npm et pub | `dotnet list package --vulnerable` et `npm audit` : 0 vulnérabilité | **Corrigé** : l'analyse promise « dans le pipeline » n'existait pas ; job CI `dependencies` (échoue sur une vulnérabilité connue) et Dependabot hebdomadaire (D82) |
| A07 Authentification défaillante | Jeton d'accès 15 min, rotation du jeton de rafraîchissement avec détection de réutilisation, blocage après 5 échecs, limitation de débit, réponse identique numéro inconnu ou mot de passe faux, suspension effective | Tests d'authentification (S1-01 à S1-03), AT-01 | Conforme |
| A08 Intégrité des données | Historique des statuts et journal en ajout seul (déclencheur PostgreSQL), conditions figées à l'accord, rappels de l'opérateur signés et rejoués sans effet | `A_stale_version_is_refused_and_the_history_cannot_be_changed`, `Operator_callbacks_must_be_signed…` | Conforme |
| A09 Journalisation insuffisante | Journal des actions sensibles lisible par l'administration (EP-093), Serilog structuré avec `traceId`, secrets masqués dans les journaux (jetons, liens signés) | `LoggingTests`, AT-13 (décision journalisée) | Conforme |
| A10 Falsification de requête côté serveur | Le serveur n'émet aucune requête vers une adresse fournie par un utilisateur (les liens de preuve sont stockés, jamais ouverts) | Revue du code : aucun `HttpClient` dans `backend/src` | Sans objet en V1 |

Aucune faille critique connue à l'issue de la revue. L'édition 2025 du Top 10 ajoute « défaillances de
la chaîne d'approvisionnement logicielle » (couverte par A06 ci-dessus : verrous et audit) et
« mauvaise gestion des conditions exceptionnelles » (couverte par le gestionnaire d'erreurs unique :
aucune trace de pile renvoyée, `problem+json` avec `traceId`).

## 4. Valeurs proposées pour le chapitre 5

### Tableau 32 : couverture fonctionnelle

| Module fonctionnel | Fonctionnalités | Statut proposé | Observations |
|---|---|---|---|
| Comptes, profils et vérification minimale | F01, F02 | Réalisé | Compte unique, capacités client, prestataire et livreur ; vérification des pièces par l'administrateur |
| Catalogue, recherche et carte | F03, F05, F06, F19 | Réalisé | Carte au niveau du quartier (ajoutée au lot 9) |
| Expression d'un besoin et propositions | F07 à F09 | Réalisé | Demandes indexées sur les services et la couverture |
| Commande et Prestation | F11, F12, F15, F17 | Réalisé | 7 statuts, historique horodaté non modifiable, expiration à 48 h |
| Validation, évaluation et litiges | F20 à F22, F24 | Réalisé | Validation automatique à 72 h, décision de l'administrateur à l'écran |
| Règlement et commission | F13, F14 | Réalisé en environnement de test | Opérateur Mobile Money simulé ; compte marchand et préautorisation réels hors V1 |
| Livraison de proximité | F29 | Réalisé | Remise par code, frais forfaitaires par ville |
| Notifications, journal et supervision | F16, F25 | Réalisé, notifications dans l'application | Push et e-mail hors V1 (D83) : notifications dans l'application seulement |
| Administration | F23 | Réalisé | Utilisateurs et permissions, vérifications, offres, catégories, litiges, prestations, commissions, paramètres, journal |
| Déploiement conteneurisé | — | Réalisé | Docker Compose complet (base, API, administration), intégration continue avec audit des dépendances |

### Tableau 33 : critères de réussite

| Critère | Seuil | Résultat obtenu |
|---|---|---|
| Parcours de bout en bout (voies A et B) | 100 % des scénarios nominaux sur 4 des 5 familles pilotes | 100 % : AT-04 à AT-07 réussis sur les 4 familles (Travaux, Numérique, Vente, Domicile) |
| Règles de statut | 100 % des transitions invalides refusées | 100 % refusées (AT-10 et tests unitaires de la machine à états) |
| Contrôle d'accès | 0 accès non autorisé accordé | 0 accordé (AT-10 et tests d'intégration des 9 lots) |
| Règlement | Aucune confirmation sans le bénéficiaire | Vérifié (AT-11) : le payeur est refusé (`NOT_BENEFICIARY`), « rien reçu » remet en contestation |
| Commission | Aucun prélèvement sans mandat ; exonérations ; aucun double prélèvement | Vérifié (AT-12) : 2 exonérations, blocage sans mandat ou mandat refusé, un seul prélèvement |
| Évaluation | Avis prématuré ou en double refusé | Vérifié (AT-13) |
| Agenda | 100 % des conflits détectés, aucune double réservation | Vérifié (AT-09) |
| Performance | ≤ 2 s pour 95 % des requêtes avec 50 utilisateurs | 17 ms pour 95 % (1 000 offres : 16 ms), 0 erreur sur 5 151 requêtes |
| Sécurité | 10 catégories OWASP examinées et documentées | 10 sur 10 examinées (§ 3), 2 corrections, aucune faille critique connue |
| Tests d'acceptation | AT-01 à AT-13 exécutés | 13 sur 13 exécutés et réussis |

## 5. Restes connus

- Notifications push et e-mail : les jetons d'appareil sont enregistrés, hors V1 par décision de Marly
  (D83) : notifications dans l'application seulement ; un fournisseur (Firebase Cloud Messaging) viendra ensuite.
- HTTPS : à poser devant l'API au déploiement (proxy de terminaison) ; rien n'est exposé publiquement en V1.
- SMS et opérateur Mobile Money simulés (codes dans le journal de l'API, D48 ; numéros de test, lot 4).
