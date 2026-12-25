# Machines à états (commande, proposition, prestation, paiement, commission, livraison)

Référence : mémoire déposé, chapitre 3, section 3.3 (figures 25 à 28, tableaux 20 à 22) et tableau 18 (énumérations) ; décisions D52 à D62. Ce fichier remplace l'ancienne machine « Transaction » à fonds réservés (D09, remplacée).

Règles communes à toutes les machines :
- une transition n'est appliquée que par le composant de machine à états du module ; tout autre chemin est interdit ;
- chaque transition vérifie l'état de départ, l'acteur et la garde ; une transition non prévue répond **409** `INVALID_TRANSITION`, un acteur non autorisé **403** ;
- chaque transition acceptée incrémente `version` (concurrence optimiste), écrit une ligne `status_history` (de, vers, acteur, motif, horodatage UTC) et une ligne `action_log` si elle est sensible, puis émet un événement interne (notifications) ;
- les délais viennent de `ParametrePlateforme` (voir la fin du fichier), jamais du code.

## 1. Commande (voie A)

États : `Pending` (En attente), `Accepted` (Acceptée), `Cancelled` (Annulée), `Expired` (Expirée). Finals : tous sauf `Pending`.

| De → Vers | Acteur | Garde | Effets |
|---|---|---|---|
| (création) → Pending | client | offre valable (Publiée, prestataire actif, articles choisis disponibles) ; le client n'est pas le prestataire | lignes de commande, adresse, mode de remise, créneau souhaité, mode de paiement prévu (repris du mode préféré) enregistrés ; prestataire notifié |
| Pending → Accepted | prestataire | dans les 48 h ; **aucune commission exigible impayée** (D54) ; conflit de créneau signalé (refus si le créneau est déjà occupé par une prestation planifiée) | le prestataire renseigne les conditions (prix, acompte éventuel, délai, date de début) ; crée la prestation `PendingValidation` |
| Pending → Cancelled | client (retrait) ou prestataire (refus, motif) | | `cancelledBy` et `reason` enregistrés |
| Pending → Expired | système | 48 h sans réponse | client notifié |

## 2. Demande et proposition (voie B)

Demande : `Open` (Ouverte), `Assigned` (Attribuée), `Expired` (Expirée), `Closed` (Fermée). Une demande est liée à un service ; seuls les prestataires qui ont ce service **et** dont la couverture contient le lieu de la demande la voient (une demande à distance n'a pas de filtre géographique).

Proposition : `Active`, `Selected` (Retenue), `NotSelected` (NonRetenue), `Withdrawn` (Retirée).

| De → Vers | Acteur | Garde | Effets |
|---|---|---|---|
| (création) → Active | prestataire | demande `Open`, prestataire éligible, une seule proposition active par prestataire et par demande, aucune commission exigible impayée | prix, délai, arrangement de règlement (paiement unique ou acompte + solde), message |
| Active → Withdrawn | prestataire | avant le choix du client | |
| Active → Selected | client | demande `Open` | crée la prestation **`Scheduled`** (la proposition vaut accord) ; la demande passe `Assigned` ; les autres propositions actives passent `NotSelected` |
| Active → NotSelected | système | une autre proposition est retenue, ou la demande expire | |
| NotSelected → Active | système | la prestation issue de la demande est révoquée **avant** son démarrage et la demande n'a pas expiré | la demande rouvre (`Assigned` → `Open`), prestataires notifiés |
| Active → NotSelected | client | demande `Open` (EP-049, motif facultatif) | libère une place ; l'auteur est notifié (D77) |
| Active → NotSelected | système | la demande est fermée par le client (EP-042) | auteurs notifiés |
| Selected → NotSelected | système | la prestation issue de la proposition est révoquée avant son démarrage | seules les propositions écartées **par ce choix** redeviennent `Active` (D77) |

Précisions (D77) : un prestataire répond **une seule fois** à une demande, même après avoir retiré sa proposition (ALREADY_PROPOSED) ; le plafond `maxPropositionsParDemande` compte les propositions actives et se contrôle sur la version de la demande (VERSION_CONFLICT en cas de course) ; aucune ligne d'historique n'est écrite pour la demande et la proposition (le dictionnaire limite `HistoriqueStatut` à Commande, Prestation, Paiement et Livraison), la prestation issue du choix a la sienne.

## 3. Prestation

États : `PendingValidation` (En attente de validation), `Scheduled` (Planifiée), `InProgress` (En cours), `Completed` (Terminée), `Validated` (Validée), `Disputed` (Contestée), `Revoked` (Révoquée). Finals : `Validated`, `Revoked`.

Les conditions (prix, acompte, délai, lieu, modalité, mode de remise, arrangement de règlement) sont **figées** à la naissance de la prestation et ne changent plus, même si l'offre est modifiée.

| De → Vers | Acteur | Garde | Effets |
|---|---|---|---|
| (naissance) → PendingValidation | système | commande acceptée (voie A) | client invité à valider les conditions |
| PendingValidation → Scheduled | client | | créneau réservé |
| PendingValidation → Revoked | client (refus, motif) ou système | refus, ou 48 h sans réponse | créneau libéré |
| (naissance) → Scheduled | système | proposition retenue (voie B) | |
| Scheduled → InProgress | prestataire | date de début atteinte ; si un acompte est convenu, paiement d'acompte `Confirmed` | rappel envoyé à la date |
| Scheduled → Revoked | client ou prestataire | motif obligatoire | créneau libéré ; l'acompte éventuel se règle entre les parties ; si l'origine est une proposition, la demande rouvre |
| InProgress → Completed | prestataire | au moins un justificatif déposé ; pour une vente livrée par ServNova, livraison `Confirmed` | fenêtre de 72 h ouverte, client notifié |
| InProgress → Revoked | client ou prestataire | motif obligatoire ; aucun litige ouvert | arrêt acté, sans litige |
| InProgress → Disputed | client ou prestataire | désaccord pendant l'exécution | litige ouvert ; plus de révocation par les parties |
| Completed → Validated | client, ou système après 72 h sans contestation | | ouvre la phase de paiement (solde) et les évaluations |
| Completed → Disputed | client | dans les 72 h, motif obligatoire | litige ouvert, validation automatique suspendue |
| Disputed → Validated | administrateur | décision : classement sans suite, avertissement ou correction d'avis | décision et motif journalisés, parties notifiées |
| Disputed → Revoked | administrateur | décision : révocation de la prestation | idem |

**Clôture (D76).** La validation automatique est une tâche planifiée (acteur système). Un litige au plus par prestation ; la décision de l'administrateur ne rembourse rien (D53) : RevocationPrestation mène à Revoked, toute autre décision à Validated ; Suspension suspend en plus le compte de la partie visée, CorrectionAvis masque les avis de la prestation. Les évaluations croisées s'ouvrent à Validated, pour `fenetreEvaluation` jours.

**Reprise après révocation (D75).** `Revoked` reste final. Le client peut commander à nouveau l'offre : c'est une nouvelle commande (EP-051, `resumesPrestationId`) qui suit tout le cycle. Le prestataire peut, une fois, proposer cette reprise au client (EP-127), sauf s'il a lui-même révoqué ; la proposition ne change aucun statut.

**Devis (D91).** Les conditions et la proposition peuvent porter un devis : la liste des outils et matériaux compris dans le prix. Avec un devis, acompte ≤ total des articles ≤ prix ; sans devis, acompte < prix. Le devis est figé avec les conditions.

Un besoin imprévu passe par un devis complémentaire, qui ne change ni les conditions ni le statut de la prestation. États : `Pending` (EnAttente), `Accepted` (Accepte), `Refused` (Refuse), `Withdrawn` (Retire), `Lapsed` (Caduc). Finals : tous sauf `Pending`.

| De → Vers | Acteur | Garde | Effets |
|---|---|---|---|
| (création) → Pending | prestataire | prestation `Scheduled` ou `InProgress`, motif, au moins un article, aucun autre devis en attente | client notifié |
| Pending → Accepted | client | prestation `Scheduled` ou `InProgress` | paiement `Supplement` (Complement) `Expected`, en plus du prix ; prestataire notifié |
| Pending → Refused | client | motif facultatif | prestataire notifié ; la prestation continue comme convenu |
| Pending → Withdrawn | prestataire | | |
| Pending → Lapsed | système | la prestation passe `Completed`, `Disputed` ou `Revoked` | |

Le paiement n'est **pas** un statut de la prestation : il est porté par `Paiement` (section 4).

## 4. Paiement (règlement direct, D53)

États : `Expected` (Attendu), `Declared` (Déclaré), `Confirmed` (Confirmé), `Contested` (Contesté : « rien reçu »). Nature : `Deposit` (Acompte), `Balance` (Solde), `DeliveryFee` (FraisLivraison) ou `Supplement` (Complement, D91). Un paiement par bénéficiaire et par nature : la vente livrée en a deux (vendeur, livreur).

| De → Vers | Acteur | Garde | Effets |
|---|---|---|---|
| (création) → Expected | système | acompte convenu (à la planification) ; solde (à la validation) ; frais de livraison (à la remise) ; complément (à l'acceptation d'un devis complémentaire, D91) | montant issu des conditions figées |
| Expected → Declared | client | mode effectif choisi (Espèces ou MobileMoney) | bénéficiaire notifié |
| Declared → Confirmed | bénéficiaire uniquement | | mode effectif enregistré ; **commission calculée** (section 5) |
| Declared → Contested | bénéficiaire | « je n'ai rien reçu » | client notifié ; peut déclarer à nouveau (Contested → Declared) ; l'administrateur voit le signalement |
| Contested → Declared | client | nouvelle déclaration | |

Aucun paiement n'est confirmé sans l'action du bénéficiaire. La plateforme ne détient, ne réserve et ne rembourse aucun fonds.

## 5. Commission, mandat et encaissement (D54)

À chaque paiement `Confirmed` : `commission = part du bénéficiaire × tauxCommission` (entier, arrondi au franc inférieur). Si le compteur d'opérations confirmées du bénéficiaire est ≤ `nombreExonerations` (2), la commission est `Exempted` (Exonérée), sinon `Due`.

Mandat : `NotRequested`, `PendingApproval`, `Approved`, `Refused`, `Revoked`, `Expired`. La demande de mandat part à la première commission `Due`.

Encaissement (tentative de prélèvement) : `Initiated`, `Succeeded`, `Failed` (cause : solde insuffisant, mandat invalide, erreur technique). Une commission `Due` avec mandat `Approved` déclenche un encaissement ; `Succeeded` → commission `Settled` (Réglée) ; `Failed` → nouvelle tentative selon `nombreRelances` et `intervalleRelance`. Une réponse incertaine de l'opérateur est rejouée avec la **même clé d'idempotence** : jamais deux prélèvements pour une commission.

Blocage : tant qu'un bénéficiaire a une commission `Due` exigible (mandat non approuvé, refusé, révoqué, expiré, ou prélèvements en échec au-delà de `delaiRegularisation`), il ne peut plus accepter de commande, envoyer de proposition ni prendre de livraison. Les prestations en cours continuent.

## 6. Livraison (D60)

États : `AwaitingCourier` (EnAttenteLivreur), `TakenOver` (PriseEnCharge), `PickedUp` (Ramassée), `Delivered` (Livrée), `Confirmed` (Confirmée), `Expired` (Expirée), `Cancelled` (Annulée).

| De → Vers | Acteur | Garde | Effets |
|---|---|---|---|
| (création) → AwaitingCourier | système | vente avec remise « Livraison ServNova », vendeur déclare l'article prêt | publiée aux livreurs dont la couverture contient le point de ramassage ; code de remise généré (montré au client seul, stocké haché) |
| AwaitingCourier → TakenOver | livreur | premier arrivé ; aucune commission exigible impayée | disparaît de la liste des autres livreurs |
| TakenOver → PickedUp | livreur | | client notifié |
| PickedUp → Delivered → Confirmed | livreur | saisie du bon code (essais limités, `essaisCodeRemise`) | la vente peut passer `Completed` ; paiement des frais au livreur attendu |
| AwaitingCourier → Expired | système | aucun preneur après `delaiLivraisonSansPreneur` | vendeur et client notifiés |
| TakenOver/PickedUp → Cancelled | administrateur | décision tracée | |
| Expired → AwaitingCourier | vendeur | prestation encore EnCours (EP-098 de nouveau) | nouvelle échéance, livreurs de nouveau notifiés |
| tout état non final → Cancelled | partie ou administrateur | révocation de la prestation (EP-120, décision de litige) | livreur et parties notifiés |

Précisions du lot 7 (D78) : le vendeur ne déclare l'article prêt que si la prestation est EnCours ; `Delivered` est une étape à part (le livreur dit « je suis arrivé »), `Confirmed` exige le code ; le code n'est jamais stocké (dérivé par HMAC d'une clé serveur et d'un sel) ; un mauvais code compte un essai même si la requête échoue, puis CODE_LOCKED. À la confirmation, le paiement FraisLivraison (client vers livreur) passe Attendu.

Suivi en direct (D90) : la position du livreur ne change aucun statut. Elle n'est acceptée qu'en `TakenOver` et `PickedUp`, et la dernière position est effacée au passage à `Delivered` ou `Cancelled`.

## 7. Tâches planifiées

| Tâche | Effet | Paramètre |
|---|---|---|
| Expiration des commandes | Pending → Expired | `delaiReponsePrestataire` = 48 h |
| Expiration des conditions non validées | PendingValidation → Revoked | `delaiValidationConditions` = 48 h |
| Validation automatique | Completed → Validated | `fenetreContestation` = 72 h |
| Expiration des demandes | Open → Expired, propositions → NotSelected | `dureeDemande` = 72 h |
| Expiration des livraisons sans preneur | AwaitingCourier → Expired | `delaiLivraisonSansPreneur` |
| Effacement des positions de livreur trop anciennes (D90) | aucune transition | `conservationPositionLivreur` = 30 min |
| Relance des prélèvements | nouvel encaissement | `nombreRelances`, `intervalleRelance` |

## 8. Paramètres (ParametrePlateforme)

`tauxCommission` 5 % ; `nombreExonerations` 2 ; `maxServicesPrestataire` 3 ; `delaiReponsePrestataire` 48 h ; `delaiValidationConditions` 48 h ; `fenetreContestation` 72 h ; `fenetreEvaluation` 7 jours ; `dureeDemande` 72 h ; `plafondPropositions` 10 ; `nombreRelances` 3 ; `intervalleRelance` 24 h ; `delaiRegularisation` 7 jours ; `essaisCodeRemise` 5 ; `delaiLivraisonSansPreneur` 24 h ; `fraisLivraisonZone` (par ville) ; `intervallePositionLivreur` 10 s ; `conservationPositionLivreur` 30 min.

Valeurs fixées par le mémoire : 5 %, 2 exonérations, 3 services, 48 h, 72 h. Les autres sont des valeurs de départ proposées, modifiables par l'administrateur.
