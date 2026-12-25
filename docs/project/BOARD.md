# Tableau des tâches

Depuis le 2026-12-18, une seule instance (Claude) porte le projet pour Marly (D63), et le mémoire déposé fait foi (D52). Plan par lots : chaque lot se termine par un essai réel (mobile ou web) contre le backend. Statuts : À faire, En cours, En revue, Terminé.

| Lot | Contenu | Maquettes | Statut | Branche |
|---|---|---|---|---|
| 0 | Remise en ordre : fusion des branches en attente, décisions D52 à D63, machines à états, dictionnaire (30 classes), contrat (117 routes) et OpenAPI réalignés sur le mémoire ; versions EF Core figées ; vérification du contrat en CI | — | Terminé (PR #20) | chore/lot0-realign-memoire |
| 1 | Socle backend : authentification (EP-001 à EP-008), compte et capacités client / prestataire / livreur, localités du Congo, catégories et services, fichiers, paramètres, permissions ; brancher l'authentification mobile et les catégories admin sur la vraie API | D01, D03 | En revue : backend (PR #21) ; lot 1b, fronts branchés sur l'API (administration : catégories ; mobile : authentification, compte, profil prestataire, services, vérification) | feat/lot1-backend-socle, feat/lot1b-fronts-api |
| 2 | Catalogue : profil prestataire (3 services, couverture), offres et articles, modes de remise, recherche, fiche, profil public, carte | D03, D05 | En revue : offres, articles, créneaux, recherche, fiche, profil public, validation admin (EP-026 à EP-035, EP-037, EP-086 à EP-088) et notifications (EP-109 à EP-112) ; reste la carte (EP-036) | feat/lot2-offers-notifications |
| 3 | Voie A : commande, acceptation sous 48 h, créneaux, prestation aux conditions figées, 7 statuts, historique, justificatifs | D09, D10, D11, D16 | En revue : commandes (EP-051 à EP-054, EP-116, EP-117), prestations (EP-062 à EP-069, EP-118 à EP-120), tâches planifiées (expiration des commandes et des conditions) ; mobile : commander, Commandes (deux rôles), commande reçue, suivi de prestation ; essai complet dans Chromium | feat/lot3-voie-a |
| 4 | Règlement direct et commission : déclaration, confirmation, « rien reçu », commission 5 %, exonération, mandat et encaissement simulés, blocage | D20, D21, D23 | En revue : paiements (EP-055 à EP-057, EP-121), commissions et mandat (EP-059, EP-060, EP-122, EP-123), rappels signés (EP-058), opérateur simulé, écrans mobiles D20, D21, D23 ; données de démonstration (D74) ; retours de Marly (D75 : reprise après révocation, photos d'articles en galerie) | feat/lot4-payments, feat/lot4b-relaunch-item-photos |
| 5 | Clôture : validation et validation automatique 72 h, évaluation croisée, contestation | D25, D26, D27 | En revue : validation automatique, litiges (EP-070 à EP-072), prise et décision par l'administrateur (EP-074, EP-075, EP-077), évaluations (EP-073), note et avis publics (EP-019, EP-020) ; mobile : contester, suivre le litige, ajouter une preuve, évaluer (D76) ; l'écran web des litiges vient au lot 8 | feat/lot5-closure |
| 6 | Voie B : demande, diffusion par service et couverture, proposition privée (acompte + solde), comparaison, sélection | D12, D13 | En revue : demandes (EP-038 à EP-043), propositions (EP-044 à EP-047), comparaison, refus et choix qui ouvre la prestation planifiée (EP-048 à EP-050), expiration et réouverture après révocation ; mobile : publier, mes demandes, comparer, retenir ; fil et propositions du prestataire (D77) | feat/lot6-voie-b |
| 7 | Livraison : livraisons disponibles, prise en charge, remise par code | D18, D19 | En revue : article prêt (EP-098), livraisons à prendre et mes livraisons (EP-099, EP-128), prise en charge, ramassage, arrivée (EP-100 à EP-102), remise par code (EP-097, EP-103), frais payés au livreur, expiration et relance, annulation à la révocation ; mobile : mode Livreur, « Devenir livreur », option Livraison ServNova, carte Livraison de la prestation (D78) | feat/lot7-delivery |
| 8 | Administration web : supervision, profils et vérifications, utilisateurs, litiges, journal, offres en vérification | D32 | En revue : menu par permission et tableau de bord, vérifications (EP-083 à EP-085), litiges à l'écran, prestations (EP-126), utilisateurs et permissions, commissions, paramètres, journal (EP-093) (D79) | feat/lot8-admin-web |
| 9 | Recette : notifications, docker-compose complet, AT-01 à AT-13, revue OWASP, test de charge, captures et tableaux 32 et 33 du mémoire | — | En revue : AT-01 à AT-13 automatisés (13/13), carte des prestataires (EP-036, F19) au backend et au mobile, plateforme complète dans docker compose, test de charge (50 utilisateurs, 0 erreur, p95 17 ms), revue OWASP (en-têtes, bannière, audit des dépendances), valeurs proposées des tableaux 32 et 33 (`docs/recette.md`) ; reste : notifications push et e-mail (fournisseur à choisir), captures | feat/lot9-recette |
| 10 | Refonte visuelle : palette et police des maquettes, en-tête et barre de navigation du mobile, administration restylée (D84), page « Qui êtes-vous ? » (D85), écrans alignés sur les maquettes (D86) | D09, D11, D18, D32 | En revue | feat/design-refresh |
| 11 | Au-delà du mémoire : messagerie rattachée à la prestation (F18, D89) : EP-129 à EP-131, classe Message, badge des non lus, lecture par l'administrateur en cas de litige | — | En revue | feat/messagerie |
| 12 | Au-delà du mémoire : suivi du livreur en direct (D90), EP-132 à EP-134 ; partage volontaire, carte du client et du vendeur | — | En revue ; reste l'essai sur un vrai téléphone Android | claude/project-thread-76mdrl |
| 13 | Devis des outils et matériaux : liste d'articles dans les conditions et la proposition, acompte limité à leur total, devis complémentaire en cours de prestation (EP-140 à EP-143, D91) ; les lignes 11 et 12 sont prises par les PR 33 et 34 | — | En revue | claude/project-thread-tmi8py |
| 14 | Quartiers et Cameroun : 277 quartiers sourcés, choix ville puis quartier, couverture de quartier, carte centrée sur le lieu choisi, deuxième pays (+237, MTN et Orange) (D92) | — | En revue : essai de Marly attendu avant fusion | claude/project-thread-qzi7zh |
| — | Branche d'essai : lignes 11 à 14 réunies pour un seul lancement ; jamais fusionnée sans l'accord de Marly, les PR 33, 34, 52 et 53 restent ouvertes | — | Essai de Marly attendu | claude/project-thread-h0kgxp |

## Branches traitées au lot 0

| Branche | Sort |
|---|---|
| docs/openapi-p07-r2 (avec docs/contract-v0.2-schemas) | Fusionnée (contrat v0.2, OpenAPI, codes d'erreur), puis réalignée |
| docs/architecte-s1-t1 | Fusionnée (spécifications S1-T1 à S1-T5, D36 à D50) ; persistance livrée renumérotée D51 |
| fix/fw01-admin-review | Fusionnée (correctifs de l'administration web) |
| feat/fr12 à fr16, feat/s1-t0-backend-skeleton | Déjà intégrées à main (aucun commit propre) : à supprimer |
| feat/p04-mobile-l10n | Abandonnée (D37) |
| docs/architecte-2026-11-24 | Obsolète (contenu repris par les branches plus récentes) |

## Historique avant le 2026-12-18

### Tranche S1 : socle (voir `docs/plan-S1.md`)
| ID | Tâche | Dépend de | Statut | Propriétaire | Branche |
|---|---|---|---|---|---|
| S1-T0 | Initialisation de la solution, santé, erreurs, CI | PM-04 | Terminé | Claude (développeur backend) | feat/s1-t0-backend-skeleton |
| S1-T1 | Noyau partagé et persistance | S1-T0 | En revue | Claude (développeur backend) | feat/s1-t1-shared-kernel |
| S1-T2 | Pays et localités | S1-T1, OP-09 | À faire | | |
| S1-T3 | Authentification | S1-T1 | À faire | | |
| S1-T4 | Compte et appareils | S1-T3 | À faire | | |
| S1-T5 | Permissions et journal | S1-T3 | À faire | | |
| S1-T6 | Catégories et attributs | S1-T5 | À faire | | |
| S1-T7 | Fichiers | S1-T3 | À faire | | |
| S1-T8 | Profil prestataire | S1-T2, S1-T6, S1-T7 | À faire | | |
| S1-T9 | Paramètres | S1-T5 | À faire | | |
| S1-T10 | Durcissement et recette | S1-T0 à S1-T9 | À faire | | |

### Fronts (à détailler après PM-02)
| ID | Tâche | Dépend de | Statut | Propriétaire | Branche |
|---|---|---|---|---|---|
| FR-01 | Mobile : authentification. Tranche 1 : connexion (EP-004), renouvellement avec rotation (EP-005), déconnexion (EP-006), session, jeton derrière une interface de stockage. Tranche 2 : inscription et vérification du téléphone (EP-001 à EP-003), écrite sur feat/fr01-signup ; flutter analyze « No issues found » et flutter test 271 tests réussis le 2026-11-27 (poste de Gilles, avec FR-09) ; pas d'essai à l'écran ni contre le backend ; stockage sécurisé (D31) validé et écrit | S1-T3 | En cours | Claude (développeur mobile) | feat/fr01-mobile-auth (tranche 1 faite : flutter test 172 réussis le 2026-11-24, poste de Gilles ; D31 validée : stockage sécurisé du jeton écrit le 2026-11-25, pas encore exécuté) |
| FR-09 | Mobile : devenir prestataire (EP-011), écran de saisie (nom commercial, localité, zone d'intervention, 1 à 5 domaines) depuis l'onglet Compte du client ; la coque recharge le compte et propose la bascule de rôle | FR-01 | En cours | Claude (développeur mobile) | feat/fr09-become-provider (écrite le 2026-11-26 ; flutter analyze propre et 271 tests réussis le 2026-11-27, poste de Gilles ; pas d'essai à l'écran ; empilée sur feat/fr01-signup) |
| FR-10 | Mobile : mot de passe oublié (EP-007, EP-008) depuis la page de connexion : demande du code, puis code et nouveau mot de passe ; retour à la connexion avec un message | FR-01 | En cours | Claude (développeur mobile) | feat/fr10-password-reset (écrite le 2026-11-27, NON exécutée, empilée sur feat/fr09-become-provider) |
| FR-11 | Mobile : profil public d'un prestataire (EP-019) et ses avis (EP-020), ouvert depuis « Voir le profil » du détail d'une offre ; une offre du profil rouvre son détail | FR-04 | En cours | Claude (développeur mobile) | feat/fr11-public-profile (écrite le 2026-11-27, NON exécutée, empilée sur feat/fr10-password-reset) |
| FR-12 | Mobile : modifier son compte (EP-010), nom affiché et e-mail, depuis l'onglet Compte du client | FR-09 | En cours | Claude (développeur mobile) | feat/fr12-edit-account (écrite le 2026-11-29, NON exécutée, empilée sur feat/fr11-public-profile) |
| FR-13 | Mobile : domaines d'activité du prestataire (EP-016) depuis « Mon profil professionnel » ; le sélecteur de domaines est partagé avec « Devenir prestataire » | FR-09 | En cours | Claude (développeur mobile) | feat/fr13-provider-domains (écrite le 2026-12-01, NON exécutée, empilée sur feat/fr12-edit-account) |
| FR-14 | Mobile : demande de vérification (EP-017) avec envoi du justificatif (EP-024, multipart) depuis la carte « Niveau de vérification » ; sélecteur de fichier `file_picker` derrière `FileSource` (D36, proposée) | FR-13 | En cours | Claude (développeur mobile) | feat/fr14-verification-request (écrite le 2026-12-01, NON exécutée, empilée sur feat/fr13-provider-domains) |
| FR-15 | Mobile : « Mes offres » du prestataire (EP-030), publier (EP-028) et désactiver (EP-029), onglet Mes offres | FR-13 | En cours | Claude (développeur mobile) | feat/fr15-my-offers (écrite le 2026-12-02, NON exécutée, empilée sur feat/fr14-verification-request) |
| FR-16 | Mobile : création d'une offre en brouillon (EP-026) avec les caractéristiques de la catégorie (EP-022) depuis « Mes offres » ; la modification (EP-027) attend OP-50 (h) | FR-15 | En cours | Claude (développeur mobile) | feat/fr16-offer-form (écrite le 2026-12-02, NON exécutée, empilée sur feat/fr15-my-offers) |
| FR-17 | Mobile : articles d'une offre de vente (EP-031 ajouter, EP-032 modifier et disponibilité) depuis « Mes offres » (bouton « Articles » des biens) | FR-15 | En cours | Claude (développeur mobile) | feat/fr17-offer-items (écrite le 2026-12-02, NON exécutée, empilée sur feat/fr16-offer-form) |
| FR-02 | Squelette de l'administration Next.js : connexion, gestion des catégories (écrans sur serveur factice ; branchement au vrai backend après S1-T6) | S1-T6, P-05 | En revue | Claude (développeur administration) | feat/fr02-admin-categories |
| FR-08 | Administration web alignée sur D33 à D35 : permissions[] (EP-009), catégories désactivées (EP-115), formulaires catégories (D34) | FR-02, PM-06 | En revue | Claude (développeur administration) | feat/fr08-admin-web-d33-d35 |
| FR-13 | Brancher l'administration web au vrai backend (API réelle à la place du serveur factice, contrat revérifié, jeton selon D32 / OP-30) | S1-T6, FR-08 | À faire | | |
| FR-03 | Écran de recherche d'offres (mobile) sur EP-035, EP-021, EP-023, avec le socle Flutter minimal nécessaire (client d'API, textes, infobulles) ; reste de P-04 à faire | contrat | En revue | Claude (développeur mobile) | feat/fr03-mobile-search | | FR-04 | Écran de détail d'une offre (mobile) sur EP-037, branché depuis la recherche ; commande (S3) et profil public (EP-019) à brancher plus tard | FR-03 | En revue | Claude (développeur mobile) | feat/fr04-mobile-offer-detail | | FR-05 | Tableau de bord prestataire (mobile) : EP-014, EP-009, EP-065, EP-043, EP-109 à EP-112 ; l'accès réel demande FR-01 (authentification) | FR-03, contrat | En revue | Claude (développeur mobile) | feat/fr05-mobile-provider-dashboard | | FR-06 | Profil professionnel prestataire (mobile) : EP-014, EP-015, EP-018, EP-023 ; la demande de vérification (fichier) reste à faire | FR-05 | En revue | Claude (développeur mobile) | feat/fr06-mobile-provider-profile |
| FR-04 | Écran de détail d'une offre (mobile) sur EP-037, branché depuis la recherche ; commande (S3) et profil public (EP-019) à brancher plus tard | FR-03 | En revue | Claude (développeur mobile) | feat/fr04-mobile-offer-detail |
| FR-05 | Tableau de bord prestataire (mobile) : EP-014, EP-009, EP-065, EP-043, EP-109 à EP-112 ; l'accès réel demande FR-01 (authentification) | FR-03, contrat | En revue | Claude (développeur mobile) | feat/fr05-mobile-provider-dashboard |
| FR-06 | Profil professionnel prestataire (mobile) : EP-014, EP-015, EP-018, EP-023 ; la demande de vérification (fichier) reste à faire | FR-05 | En revue | Claude (développeur mobile) | feat/fr06-mobile-provider-profile |
| FR-07 | Coque de navigation mobile : barre de navigation (barre verticale à droite, provisoire), bascule Client / Prestataire (providerStatus de EP-009), onglet mémorisé par rôle | FR-06 | En revue | Claude (développeur mobile) | feat/fr07-mobile-shell |

### Voies parallèles (voir `LANES.md`)
| ID | Tâche | Voie | Dépend de | Statut | Propriétaire | Branche |
|---|---|---|---|---|---|---|
| P-01 | Machine à états de la transaction, logique pure, tests par table de la matrice | B | S1-T1 | À faire | | |
| P-02 | Couverture, éligibilité d'une demande, règle « offre valable », logique pure | C | S1-T1 | À faire | | |
| P-03 | Interface de paiement, fournisseur simulé, états du paiement | D | S1-T1 | À faire | | |
| P-04 | Squelette Flutter : thème, i18n, infobulles d'aide, client d'API, serveur factice | E | contrat | À faire | | |
| P-05 | Squelette Next.js : connexion, client d'API, serveur factice | F | contrat | En revue | Claude (développeur administration) | feat/p05-admin-skeleton |
| P-06 | Collection de requêtes et liste de contrôle de sécurité | G | S1-T3 | À faire | | |
| P-07 | Génération du schéma OpenAPI et du serveur factice à partir du contrat | H | | À faire | | |
| P-08 | Fichier des quartiers de Brazzaville et de Pointe-Noire | Humain | | À faire | | |

### Tranches suivantes (plan détaillé à rédiger avant démarrage)
| ID | Tranche | Plan | Statut |
|---|---|---|---|
| S2 | Catalogue, recherche, carte | docs/plan-S2.md | À faire |
| S3 | Voie A et paiement | docs/plan-S3.md | À faire |
| S4 | Voie B | docs/plan-S4.md | À faire |
| S5 | Clôture et administration | docs/plan-S5.md | À faire |
| S6 | Notifications, livraison, messagerie | docs/plan-S6.md | À faire |

### Mémoire
| ID | Tâche | Dépend de | Statut | Propriétaire |
|---|---|---|---|---|
| M-01 | Reporter les modifications du registre `MEMOIRE-TRACKER.md` | P7 terminée | À faire | Humain + architecte |
| M-02 | Rédiger les chapitres 4 et 5 | P7 terminée | À faire | Humain + architecte |
