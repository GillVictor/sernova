# Consignes pour les agents IA (ServNova)

## Contexte
ServNova est une plateforme de mise en relation (Congo, V1) : le client trouve une offre et commande (voie A) ou publie une demande et choisit une proposition privée (voie B). Le règlement se fait **directement** entre les parties (espèces ou Mobile Money) ; la plateforme ne détient aucun fonds et perçoit une commission de 5 % sur la part du bénéficiaire (D53, D54). Projet de mémoire d'ingénieur : le code doit être clair, testé et défendable devant un jury.

## Sources de vérité (lire avant de coder)
0. Le mémoire déposé prime sur tout le reste (D52). Les décisions D52 à D63 résument ce qu'il impose.
1. `docs/reference/data-dictionary.xlsx` : tables, types, contraintes, énumérations, paramètres.
2. `docs/reference/api-contract.xlsx` : chemins, accès, erreurs. Ne pas inventer de route ni de champ : proposer le changement dans `docs/open-points.md` d'abord.
3. `docs/transaction-state-machine.md` : seules transitions autorisées (commande, proposition, prestation, paiement, commission, livraison).
4. `docs/decisions.md` : décisions déjà prises, à respecter.

## Pile technique
Backend : ASP.NET Core (dernière version LTS), EF Core avec Npgsql, PostgreSQL 17. Application mobile Flutter pour le client, le prestataire et le livreur (D26). Administration : Next.js. Conteneurs : Docker.

## Architecture
Monolithe modulaire, six modules alignés sur le mémoire : Accounts (comptes et localisation), Catalog, Matching (demandes, propositions, commandes), Transactions (prestation, historique, justificatifs, livraison), Payments (paiement, commission, mandat, évaluation, litige), Notifications (notifications, journal). Détails et règles de dépendance dans `docs/architecture.md`.
- Un module n'accède jamais au DbContext ou aux tables d'un autre module : il passe par une interface publique du module ou par un événement interne.
- La logique métier vit dans le domaine (entités, objets valeur, machine à états), pas dans les contrôleurs.
- Une fonctionnalité = un dossier de cas d'utilisation (requête, validation, gestionnaire, route).

## Conventions
- Code, identifiants et commentaires en anglais ; textes affichés à l'utilisateur en français via fichiers de ressources (traductions prévues). Les noms suivent le Glossaire du contrat d'API.
- Identifiants : `Guid.CreateVersion7()`. Dates : UTC, `TimeProvider` injecté (jamais `DateTime.Now`).
- Montants : objet valeur `Money` (entier en plus petite unité + devise ISO 4217). Jamais de `double` ni de `decimal` pour l'argent.
- Erreurs métier : exception de domaine avec code stable (voir feuille Erreurs du contrat), transformée en `application/problem+json` par un middleware unique.
- Validation des entrées : FluentValidation à la frontière HTTP.
- Journalisation structurée (Serilog) avec identifiant de corrélation égal à `traceId`.
- Tables en `snake_case`, un schéma PostgreSQL par module, horodatages `timestamptz`.

## Sécurité (non négociable)
- Aucun secret dans le dépôt ; configuration par variables d'environnement.
- JWT d'accès 15 min, renouvellement avec rotation et détection de réutilisation.
- Mots de passe avec `PasswordHasher` d'ASP.NET Core ; jamais renvoyés ni journalisés.
- Chaque route vérifie authentification, rôle ou permission, et propriété de la ressource (éviter les accès à la ressource d'un autre utilisateur).
- Limitation de débit sur connexion, codes SMS, code de remise, créations.
- Ne jamais exposer : téléphone ou e-mail d'un autre utilisateur, domicile précis, codes de remise en clair.
- Fichiers : liste blanche de types, taille maximale, accès par lien signé de courte durée.

## Méthode de travail pour chaque tâche
1. Lire les lignes EP concernées du contrat et les tables du dictionnaire.
2. Écrire d'abord les tests (xUnit, Testcontainers pour PostgreSQL, `WebApplicationFactory` pour l'API) : cas nominal et au moins un cas d'erreur par route.
3. Implémenter le plus petit changement qui fait passer les tests.
4. Exécuter `dotnet build` et `dotnet test` ; tout doit être vert.
5. Mettre à jour `docs/` si une décision ou une ambiguïté est apparue.
6. Commit atomique, message au format `type(module): résumé` (ex. `feat(accounts): register and verify phone`).

## Définition de « terminé »
Routes conformes au contrat (chemin, accès, erreurs), tests verts, migrations appliquées sur base vide, aucune alerte de sécurité évidente, documentation à jour.

## Interdits
- Modifier un statut (commande, prestation, paiement, livraison…) autrement que par une action de la machine à états.
- Supprimer ou modifier `HistoriqueStatut` et `JournalAction`.
- Calculer de l'argent en flottants ; écrire des montants en dur ; coder en dur les délais et plafonds (ils viennent de `ParametrePlateforme`).
- Ajouter une dépendance sans la justifier dans `docs/decisions.md`.

## Organisation du travail (D63)
Une seule instance (Claude) porte l'ensemble du projet pour Marly, avec Gilles comme auteur du mémoire.
- Début de session : lire `docs/project/BOARD.md` et les dernières entrées de `docs/project/WORKLOG.md`.
- Une branche par lot ou par fonctionnalité, fusionnée par pull request après CI verte ; jamais de push direct sur `main`.
- Fin de session : mettre à jour `BOARD.md` et ajouter une entrée au `WORKLOG.md`.
- Toute décision qui touche un diagramme ou un tableau du mémoire : une ligne dans `docs/project/MEMOIRE-TRACKER.md`.
- En cas de doute sur la sécurité, l'argent ou les données personnelles : s'arrêter et poser la question à l'humain.
