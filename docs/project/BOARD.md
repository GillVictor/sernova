# Tableau des tâches

Statuts : À faire, En cours, En revue, Bloqué, Terminé. Pour prendre une tâche : changer le statut, renseigner propriétaire et branche, committer et pousser avant de coder.

## Pilotage
| ID | Tâche | Dépend de | Statut | Propriétaire | Branche |
|---|---|---|---|---|---|
| PM-01 | Fournir le calendrier (jalons en heures : dépôt 720, moyenne 840, application terminée 960 ; capacité 160 h par semaine) | | Terminé | Humain | |
| PM-02 | Trancher les points ouverts OP-01 à OP-14 | | Terminé | Humain + architecte | |
| PM-03 | Ajouter CodeSms au dictionnaire et la route de contenu signé au contrat (OP-12, OP-13) | PM-02 | Terminé | Architecte | |
| PM-04 | Dépôt GitHub créé (https://github.com/GillVictor/sernova) ; décider de sa visibilité, protéger la branche principale, activer la CI | | Terminé | Humain | |
| PM-06 | Arbitrer OP-15 à OP-17 et les catégories désactivées (D32 à D35) ; PR docs : contrat (EP-009, EP-089, EP-091, EP-115), dictionnaire, décisions, points ouverts | | En revue | Claude (développeur backend) | docs/op-15-17-29-arbitrage |
| PM-05 | Adapter les maquettes du prestataire à Flutter (OP-11, D26) | PM-02 | À faire | Humain + architecte | |
| PM-07 | Hygiène du dépôt : `.gitattributes` (fins de ligne), identifiant Android `com.example`, fusion de FW-01 (version de Node, `typegen`), actions GitHub épinglées (OP-18) | | À faire | Humain + développeur concerné | |
| PM-08 | Fournir les heures consommées (calendrier PM-01) pour recaler les jalons | | À faire | Humain | |
| PM-09 | Valider D36 à D45 et répondre aux propositions de `open-points.md`, dont OP-41 (pays) avant S1-T2 et OP-38 (limites de débit) avant S1-T3 | | À faire | Humain | |
| PM-10 | Fermer les branches obsolètes : `docs/architecte-2026-11-24`, `docs/contract-v0.2`, `docs/openapi-p07`, `feat/p04-mobile-l10n`, `feat/fm01-client-home-request` (si poussée) | | À faire | Humain | |

## Tranche S1 : socle (voir `docs/plan-S1.md`)
| ID | Tâche | Dépend de | Statut | Propriétaire | Branche |
|---|---|---|---|---|---|
| S1-T0 | Initialisation de la solution, santé, erreurs, CI | PM-04 | En revue | Claude (développeur backend) | feat/s1-t0-backend-skeleton |
| S1-T1 | Noyau partagé et persistance (spécification détaillée dans `plan-S1.md` ; décisions D40 à D43 ; noms dans `docs/reference/naming.md`) | S1-T0 | À faire | | |
| S1-T2 | Pays et localités (spécification détaillée dans `plan-S1.md`, noms dans `naming.md` ; attend OP-41, OP-45 et OP-46) | S1-T1, OP-09 | À faire | | |
| S1-T3 | Authentification (spécification détaillée dans `plan-S1.md`, décisions D46 à D48, noms dans `naming.md` ; attend S1-T1, OP-38 et OP-33) | S1-T1 | À faire | | |
| S1-T4 | Compte et appareils (spécification détaillée dans `plan-S1.md`, décisions D50, noms dans `naming.md` ; attend S1-T3, OP-48 et OP-49) | S1-T3 | À faire | | |
| S1-T5 | Permissions et journal (spécification détaillée dans `plan-S1.md`, décisions D49, données `seed/permissions.csv` ; attend S1-T3 et S1-T4) | S1-T3 | À faire | | |
| S1-T6 | Catégories et attributs | S1-T5 | À faire | | |
| S1-T7 | Fichiers | S1-T3 | À faire | | |
| S1-T8 | Profil prestataire | S1-T2, S1-T6, S1-T7 | À faire | | |
| S1-T9 | Paramètres | S1-T5 | À faire | | |
| S1-T10 | Durcissement et recette | S1-T0 à S1-T9 | À faire | | |

> Vérification de S1-T0 par l'architecte (2026-11-30) : conforme au plan, avec des réserves listées dans `docs/project/reviews/2026-11-30-s1-t0-verification.md`. S1-T0 passe à « Terminé » quand le commit d'épinglage des versions (`a8504bf`, branche `feat/s1-t0-backend-skeleton`) est fusionné et que la CI est verte. S1-T1 est la prochaine tâche du chemin critique.

## Fronts (à détailler après PM-02)
| ID | Tâche | Dépend de | Statut | Propriétaire | Branche |
|---|---|---|---|---|---|
| FR-01 | Mobile : authentification. Tranche 1 : connexion (EP-004), renouvellement avec rotation (EP-005), déconnexion (EP-006), session, jeton derrière une interface de stockage. Tranche 2 (À faire) : inscription et vérification du téléphone (EP-001 à EP-003), stockage sécurisé (D31, paquet à valider) | S1-T3 | En cours | Claude (développeur mobile) | feat/fr01-mobile-auth (tranche 1 faite : flutter test 172 réussis le 2026-11-24, poste de Gilles ; D31 validée : stockage sécurisé du jeton écrit le 2026-11-25, pas encore exécuté) |
| FR-02 | Squelette de l'administration Next.js : connexion, gestion des catégories (écrans sur serveur factice ; branchement au vrai backend après S1-T6) | S1-T6, P-05 | En revue | Claude (développeur administration) | feat/fr02-admin-categories |
| FR-08 | Administration web alignée sur D33 à D35 : permissions[] (EP-009), catégories désactivées (EP-115), formulaires catégories (D34) | FR-02, PM-06 | En revue | Claude (développeur administration) | feat/fr08-admin-web-d33-d35 |
| FR-09 | Brancher l'administration web au vrai backend (API réelle à la place du serveur factice, contrat revérifié, jeton selon D32 / OP-30) | S1-T6, FR-08 | À faire | | |
| FR-03 | Écran de recherche d'offres (mobile) sur EP-035, EP-021, EP-023, avec le socle Flutter minimal nécessaire (client d'API, textes, infobulles) ; reste de P-04 à faire | contrat | En revue | Claude (développeur mobile) | feat/fr03-mobile-search |
| FR-04 | Écran de détail d'une offre (mobile) sur EP-037, branché depuis la recherche ; commande (S3) et profil public (EP-019) à brancher plus tard | FR-03 | En revue | Claude (développeur mobile) | feat/fr04-mobile-offer-detail |
| FR-05 | Tableau de bord prestataire (mobile) : EP-014, EP-009, EP-065, EP-043, EP-109 à EP-112 ; l'accès réel demande FR-01 (authentification) | FR-03, contrat | En revue | Claude (développeur mobile) | feat/fr05-mobile-provider-dashboard |
| FR-06 | Profil professionnel prestataire (mobile) : EP-014, EP-015, EP-018, EP-023 ; la demande de vérification (fichier) reste à faire | FR-05 | En revue | Claude (développeur mobile) | feat/fr06-mobile-provider-profile |
| FR-04 | Écran de détail d'une offre (mobile) sur EP-037, branché depuis la recherche ; commande (S3) et profil public (EP-019) à brancher plus tard | FR-03 | En revue | Claude (développeur mobile) | feat/fr04-mobile-offer-detail |
| FR-05 | Tableau de bord prestataire (mobile) : EP-014, EP-009, EP-065, EP-043, EP-109 à EP-112 ; l'accès réel demande FR-01 (authentification) | FR-03, contrat | En revue | Claude (développeur mobile) | feat/fr05-mobile-provider-dashboard |
| FR-06 | Profil professionnel prestataire (mobile) : EP-014, EP-015, EP-018, EP-023 ; la demande de vérification (fichier) reste à faire | FR-05 | En revue | Claude (développeur mobile) | feat/fr06-mobile-provider-profile |
| FR-07 | Coque de navigation mobile : barre de navigation (barre verticale à droite, provisoire), bascule Client / Prestataire (providerStatus de EP-009), onglet mémorisé par rôle | FR-06 | En revue | Claude (développeur mobile) | feat/fr07-mobile-shell |
| FR-11 | Création et gestion des offres par le prestataire (mobile) : EP-026 à EP-032, d'après la feuille Schémas | S2-T1 à T3 | À faire | | |
| FR-12 | Créneaux du prestataire (mobile) : EP-033, EP-034 | S2-T4 | À faire | | |
| FR-13 | Carte des prestataires (mobile) : EP-036 | S2-T7 | À faire | | |
| FR-14 | Accueil client d'après la maquette (EP-021, EP-035, EP-110) | OP-28, OP-40 | À faire | | |
| FR-15 | Publier une demande d'après la maquette (EP-038), sur serveur factice | FR-14, OP-40 | À faire | | |

> Note de l'architecte (2026-11-30) : l'identifiant FR-09 est utilisé deux fois, par l'administration (brancher au vrai backend, ci-dessus) et par la branche `feat/fr09-become-provider` du mobile (devenir prestataire, EP-011) ; la seconde devient FR-10. FR-02 et FR-08 restent « En revue » dans l'attente de la fusion de FW-01.

## Voies parallèles (voir `LANES.md`)
| ID | Tâche | Voie | Dépend de | Statut | Propriétaire | Branche |
|---|---|---|---|---|---|---|
| P-01 | Machine à états de la transaction, logique pure, tests par table de la matrice | B | S1-T1 | À faire | | |
| P-02 | Couverture, éligibilité d'une demande, règle « offre valable », logique pure | C | S1-T1 | À faire | | |
| P-03 | Interface de paiement, fournisseur simulé, états du paiement | D | S1-T1 | À faire | | |
| P-04 | Squelette Flutter : thème, i18n, infobulles d'aide, client d'API, serveur factice (socle livré par FR-03 à FR-07 ; textes en `fr.json`, D37 ; la branche `feat/p04-mobile-l10n` est abandonnée ; reste : infobulles d'aide sur tous les champs) | E | contrat | À faire | | |
| P-05 | Squelette Next.js : connexion, client d'API, serveur factice | F | contrat | En revue | Claude (développeur administration) | feat/p05-admin-skeleton |
| P-06 | Collection de requêtes et liste de contrôle de sécurité | G | S1-T3 | À faire | | |
| P-07 | Génération du schéma OpenAPI et du serveur factice à partir du contrat | H | | En cours | Claude (architecte) | `docs/openapi-p07-r2` (étape 1 : `docs/reference/openapi.yaml` généré du contrat, 115 opérations ; étape 2 : serveur factice commun) |
| P-08 | Fichier des quartiers de Brazzaville et de Pointe-Noire | Humain | | À faire | | |

## Tranches suivantes (plan détaillé à rédiger avant démarrage)
| ID | Tranche | Plan | Statut |
|---|---|---|---|
| S2 | Catalogue, recherche, carte | docs/plan-S2.md | Brouillon |
| S3 | Voie A et paiement | docs/plan-S3.md | À faire |
| S4 | Voie B | docs/plan-S4.md | À faire |
| S5 | Clôture et administration | docs/plan-S5.md | À faire |
| S6 | Notifications, livraison, messagerie | docs/plan-S6.md | À faire |

## Mémoire
| ID | Tâche | Dépend de | Statut | Propriétaire |
|---|---|---|---|---|
| M-01 | Reporter les modifications du registre `MEMOIRE-TRACKER.md` | P7 terminée | À faire | Humain + architecte |
| M-02 | Rédiger les chapitres 4 et 5 | P7 terminée | À faire | Humain + architecte |
