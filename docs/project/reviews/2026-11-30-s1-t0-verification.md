# Vérification de S1-T0 et état du projet, 2026-11-30

Auteur : l'architecte. Sources : le code de `main` (`69404c6`, fusion de la PR n° 10), le commit `a8504bf` de la branche `feat/s1-t0-backend-skeleton` (non fusionné), le contrat et le plan S1. **Je n'ai ni .NET ni accès à NuGet** : la revue est faite sur le code, sans compiler ni exécuter les tests. Je n'ai pas pu lire les résultats de la CI sur GitHub (limite de requêtes de l'API publique).

## 1. Verdict
S1-T0 est **conforme au plan sur le fond**. Elle passe à « Terminé » quand : (a) le commit d'épinglage `a8504bf` est fusionné ; (b) le responsable constate une CI verte sur `main` ; (c) quelqu'un a lancé `docker compose up` une fois. S1-T1 peut démarrer sans attendre : les réserves ci-dessous sont soit reprises dans S1-T1 (plan mis à jour), soit sans effet sur elle.

## 2. Ce qui a été vérifié dans le code
| Exigence | Constat |
|---|---|
| Solution et modules | `.slnx`, projet `ServNova.Api`, `ServNova.SharedKernel`, six modules (`Accounts`, `Catalog`, `Matching`, `Notifications`, `Payments`, `Transactions`) en tranches verticales : conforme à l'architecture |
| Santé | `GET /api/v1/health` → 200 `{status: "ok"}`, hors limitation de débit |
| Erreurs | problem+json avec `code` stable et `traceId` pour 401, 403, 404, 429 ; 500 sans aucun détail, exception journalisée : conforme à la convention du contrat |
| Limitation de débit | politique globale et politique stricte, 429 avec `Retry-After` ; partition par adresse |
| CORS | fermé par défaut, origines validées au démarrage, en-têtes du contrat (dont `Idempotency-Key`, `If-Match`) |
| Journaux | Serilog avec `traceId`, requêtes à niveau `Verbose` pour la santé |
| OpenAPI | `/openapi/v1.json` seulement en développement ou sur option |
| Docker | PostgreSQL 17, mot de passe hors dépôt, port lié à `127.0.0.1` |
| Codes d'erreur | Les cinq codes du backend (`UNAUTHENTICATED` 401, `FORBIDDEN` 403, `NOT_FOUND` 404, `RATE_LIMITED` 429, `INTERNAL_ERROR` 500) existent dans le contrat v0.2 avec les mêmes statuts |
| Tests et qualité | 23 tests ; analyseurs et avertissements traités comme erreurs |
| Versions | épinglées pour ce qui est utilisé (`a8504bf`) ; `10.*`, `12.*`, `4.*` restent pour les paquets pas encore utilisés |

## 3. Réserves
1. **CI non constatée** et `docker compose` jamais exécuté (voir verdict).
2. **Versions flottantes** pour les paquets à venir (Npgsql, JwtBearer, FluentValidation, Testcontainers) et pas de fichier de verrouillage NuGet : à figer à la première utilisation avec `--locked-mode` en CI (D43, S1-T1 point 11).
3. **Derrière un proxy**, la limitation de débit verrait une seule adresse : configurer `ForwardedHeaders` avec les proxys de confiance (plan S1, ajustements, T0).
4. **HTTPS, HSTS et en-têtes de sécurité** de l'API : absents, à traiter avec le déploiement (plan S1, ajustements, T0).
5. **Chiffres de limitation de débit** provisoires et pas de limite par numéro de téléphone (OP-38, proposition faite).
6. **`INTERNAL_ERROR`** n'était pas dans la feuille Erreurs : ajouté par la PR de contrat (OP-37, D42).
7. **Préfixe `api/v1`** répété dans chaque contrôleur : une convention unique en S1-T1 (point 1).
8. **Jetons de liens signés** : le chemin d'EP-114 contient un jeton que la journalisation écrirait ; masquage prévu en S1-T7.

## 4. État du projet (corrige l'état des lieux du 2026-11-24)
- `main` : backend S1-T0 ; administration web (FR-02, FR-08, aligné sur D33 à D35) ; mobile FR-03 à FR-07 et FR-01 tranche 1 ; arbitrage des points OP-15 à OP-17 (D31 à D35).
- Branches ouvertes : `feat/s1-t0-backend-skeleton` (épinglage `a8504bf`), `feat/fr01-signup` et `feat/fr09-become-provider` (mobile : inscription, devenir prestataire, 271 tests décrits comme passants), `fix/fw01-admin-review` (administration).
- Branches obsolètes, à fermer (PM-10) : `docs/architecte-2026-11-24`, `docs/contract-v0.2`, `docs/openapi-p07` (refaites sur `main` sous de nouveaux noms), `feat/p04-mobile-l10n`.
- Corrigé dans cette PR : lignes FR-03 à FR-06 du tableau des tâches fusionnées sur une seule ligne ; numéros de décisions et de points ouverts en collision (les miens passent à D36–D45 et OP-39–OP-44) ; identifiant FR-09 utilisé deux fois (note au tableau).
- Toujours à faire : `.gitattributes`, identifiant Android `com.example.servnova_mobile`, fusion de FW-01 (version de Node, `typegen`), actions GitHub épinglées (PM-07).

## 5. Suite
1. S1-T1 (spécification dans `plan-S1.md`, décisions D40 à D43, noms dans `docs/reference/naming.md`). Dès sa fusion : P-01, P-02, P-03 (logique pure) en parallèle ; S1-T2 attend OP-41 (pays de lancement) ; S1-T3 attend OP-38 (limites de débit).
2. Côté contrat : fusionner dans l'ordre `docs/contract-v0.2-schemas`, `docs/openapi-p07-r2`, puis cette PR (le test d'alignement des codes de S1-T1 lit `docs/reference/error-codes.json`, généré dans la deuxième).
3. Fronts : brancher le mobile (FR-01) et l'administration (FR-09) au vrai backend dès S1-T3 et S1-T6 ; nouvelles tâches FR-11 à FR-15.
