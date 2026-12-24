# Registre des modifications du mémoire

Le mémoire n'est pas modifié avant le dépôt final ; ce registre liste tout ce qu'il faudra y reporter. Statuts : À faire, Fait.

| # | Où | Modification | Source | Statut |
|---|---|---|---|---|
| M01 | Ch. 3, figure 26 | `Utilisateur–Permission` 0..* ; `ProfilPrestataire` : lieuTravail, domicile, localisationActive, modeCouverture, rayonKm (tauxAchèvement et noteMoyenne dérivés) ; association avec `Catégorie` (domaines) ; supprimer `Offre–Localité` ; `Offre` : devise, statut ; ajouter `Offre–ValeurAttribut` ; rattacher `Créneau` au `ProfilPrestataire` (plus à l'offre) ; `Catégorie` : famille, niveauVérificationMin ; renommer l'étiquette « parent » en « décrite par » | decisions D04 à D06 | À faire |
| M02 | Ch. 3, figure 27 | Scinder en deux figures (mise en relation, transaction) ; ajouter `LigneTransaction`, `Conversation`, `Message` ; `Transaction` : type, dateLimiteConfirmation, adresseIntervention, prestataire vers `ProfilPrestataire`, contrainte xor ; `Livraison` : codeRemiseHaché ; associations Créneau–Transaction et Transaction réflexive ; `Demande` : nbDestinataires, maxPropositions ; `Justificatif` : auteur | D07, D08, D14 | À faire |
| M03 | Ch. 3, figure 28 | `Paiement` : dateConfirmation, motifÉchec, statuts Initié/Réservé/Libéré/Remboursé/Échoué ; `Litige` : montantRembourse, preuves ; `Notification–Demande` | D09 | Annulée (D52 : le mémoire déposé fait foi) |
| M04 | Ch. 3, texte | « vingt-quatre classes » devient « vingt-huit classes » ; texte annonçant trois vues devient quatre | | À faire |
| M05 | Ch. 3, tableau des choix de conception | Remplacer « Localité portée par l'offre » ; ajouter fonds réservés, diffusion des demandes et plafond, conversation rattachée au contexte | D04 à D09 | Annulée (D52 : le mémoire déposé fait foi) |
| M06 | Ch. 2, section 1 et Tableau 15 | Remplacer par le tableau fondé sur les fonctionnalités F01 à F29 (fichier Chapitre2_comparaison_fonctionnalites.docx) ; compléter les cellules « ? » ; supprimer le score /18 | | À faire |
| M07 | Ch. 2, conclusion | Réécrire à partir du nouveau tableau ; mettre à jour F18 si la messagerie est livrée | | À faire |
| M08 | Ch. 1, résultats attendus | « Cinq familles modélisées, quatre livrées de bout en bout, la cinquième selon l'avancement » ; corriger « quatre » ou cinq services pilotes | D11 | À faire |
| M09 | Ch. 1 et 3 | F19 classée A ; vocabulaire « recherche d'offres » et « carte des offres » | D02, D12 | À faire |
| M10 | Ch. 1, périmètre hors V1 | Retirer la messagerie si elle est livrée ; mettre à jour le Tableau 15 | D08 | À faire |
| M11 | Ch. 1 et 3, stack | Si le front du prestataire passe sur Flutter : contraintes non fonctionnelles, figures 30 à 32, maquettes | OP-11 | À faire |
| M12 | Ch. 1 | Compléter les espaces réservés : effectifs par pays, sources, seuil à ajuster, « tableau 3.X » | | À faire |
| M13 | Pages liminaires | Date de soutenance, dédicace, remerciements, résumé, abstract ; erreurs de sommaire | | À faire |
| M14 | Figures | Aligner la liste des figures et la numérotation du texte | | À faire |
| M15 | Enquête | Pourcentages arrondis (certains dépassent 100 %) ; effectifs par pays | | À faire |
| M16 | Bibliographie | Ajouter des références académiques sur les plateformes et le cadre réglementaire | | À faire |
| M17 | Ch. 4 et 5 | À rédiger après la réalisation : architecture, choix de la pile, copies d'écran, mesures, conclusion et perspectives (acompte, jalons, réservation différée) | | À faire |
| M18 | Ch. 3, outils utilisés | Aligner la liste (Figma, Lucidchart, Mermaid, outils de la pile) | | À faire |
| M19 | Ch. 3, diagrammes de classes (fig. 26) et dictionnaire | ProfilPrestataire : `tauxAchevement` redéfini (prestations achevées) et ajout de `completudeProfil` ; photo de profil ; relation OffrePhoto si OP-39 est accepté | OP-24, OP-39 | À faire |
| M20 | Ch. 3, conception de l'API | Le contrat devient la source des schémas (feuille Schémas, 22 objets), du fichier OpenAPI généré (115 opérations) et de 86 codes d'erreur stables ; principe « un front ne devine pas un schéma » (D38) | Contrat v0.2 | À faire |
| M21 | Ch. 4, méthode de réalisation | Fronts développés avant le backend, sur serveur factice ; leçons : écarts maquettes et contrat (OP-40), collisions de numéros de décisions et de tâches, branches annoncées mais non poussées | État des lieux du 2026-11-30 | À faire |
| M22 | Ch. 1 et 2, périmètre géographique | Selon OP-41 : Congo (adapter les maquettes, Dakar devient Brazzaville) ou Sénégal (jeu de départ, enquête, devise XOF) | OP-41 | À faire |
| M23 | Ch. 4, recherche, carte et persistance | Choix sans PostGIS en V1 (Haversine, pg_trgm), cible de performance et mesure (D39) ; un schéma par module et un DbContext par module (D40) | D39, D40, plan S2 | À faire |

| M19 | Ch. 3, tableau 19 et texte « 24 classes » | Le dictionnaire compte 30 classes (ajout de ProfilLivreur, LigneCommande, ConditionsFigees, MandatPrelevement, TransactionEncaissement, Verification) : corriger le nombre ou préciser « classes métier » | D54, D60, D61 | À faire |
| M20 | Ch. 4, tableau 23 | PostgreSQL 17 (et non 16) | docker-compose | À faire |
| M21 | Ch. 4, tableaux 23 et 25, § 2.4 | Retirer SignalR et la messagerie F18 (hors V1, D57) ; remplacer les routes du tableau 25 par celles du contrat (ex. /orders/{id}/accept, /payments/{id}/confirm) | D56, D57 | À faire |
| M22 | Ch. 5, tableaux 32 et 33 | Renseigner les statuts réels et les résultats AT-01 à AT-13 à la fin de la réalisation | Recette | À faire |
| M23 | Ch. 4, § 2.1 et 2.3 | Remplacer « (Texte à insérer ici) » | | À faire |
| M24 | Ch. 4, architecture (modules) | Le projet transverse `ServNova.Platform` (paramètres de la plateforme, fichiers) s'ajoute aux six modules ; les services d'un prestataire (ProfilCategorie) sont rangés dans le module Catalogue, qui dépend des Comptes. À mentionner si le schéma des modules est détaillé | D64, D65 | À faire |
| M25 | Ch. 3, diagramme d'états de la prestation et ch. 4, § sécurité | La date de début convenue est une date et une heure ; l'adresse du client n'est visible du prestataire qu'après acceptation ; la création d'une commande exige une clé d'idempotence (D72) | D72 | À faire |
| M26 | Ch. 3, diagramme d'états du paiement et classes Paiement, Commission ; ch. 4, sécurité | Le paiement garde le client payeur ; le compteur d'exonération est le rang de la commission (un acompte et un solde comptent pour deux opérations) ; un mandat non approuvé bloque dès la première commission due ; les rappels de l'opérateur sont signés (HMAC) ; le numéro Mobile Money du prestataire est montré au client pendant le paiement seulement (décision de Marly) | D73 | À faire |
| M27 | Ch. 3, classes Commande, Prestation, Article et diagramme de séquence de la voie A | Reprise après révocation par une nouvelle commande liée (`Commande.reprendPrestation`), proposition de reprise du prestataire (`Prestation.repriseProposeeLe`) ; photo par article affichée en galerie de l'offre (D75) | Marly / Gilles | À faire |
| M28 | Ch. 3, classes Litige, Evaluation, Justificatif et diagramme d'états de la prestation ; ch. 4, sécurité | Les pièces d'un litige sont rangées à part (table des preuves du litige) ; la décision ne rembourse rien ; Suspension suspend le compte de la partie visée ; l'évaluation est ouverte 7 jours après la validation ; nouveau type de notification EvaluationRecue (D76) | D76 | À faire |
| M29 | Ch. 3, classes Demande et Proposition, diagramme d'états de la voie B ; cas d'utilisation UC05 à UC07 | Proposition : acompte, délai et date de début (comme les conditions de la voie A) ; « Refuser » = NonRetenue avec motif ; un prestataire répond une seule fois à une demande, même après un retrait ; la révocation avant le début rouvre la demande et réactive seulement les propositions écartées par ce choix ; pas d'historique pour la demande et la proposition (D77) | D77 | À faire |
