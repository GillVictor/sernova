# ServNova : backend (.NET 10)

Monolithe modulaire : `src/ServNova.Api` (API), `src/ServNova.SharedKernel`, un projet par module dans
`src/Modules/` (Accounts, Catalog, Matching, Notifications, Payments, Transactions), tests dans `tests/`.
Le contrat est dans `docs/reference/api-contract.xlsx` ; le plan de la tranche dans `docs/plan-S1.md`.

## Démarrer en local

Prérequis : SDK .NET 10 et Docker.

```
cd backend
copy .env.example .env          # puis choisir POSTGRES_PASSWORD (Windows ; cp sous Linux/macOS)
docker compose up -d            # base PostgreSQL locale
dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Port=5432;Database=servnova;Username=servnova;Password=<POSTGRES_PASSWORD>" --project src/ServNova.Api
dotnet run --project src/ServNova.Api   # profil « dev » : http://localhost:5080, migrations et données de départ
```

Le profil `dev` (`Properties/launchSettings.json`) active Development et `Seed__OnStartup=true` (migrations
et données de départ au démarrage) ; hors de ce profil, utiliser `db:migrate` puis `db:seed`. Guide
complet avec l'administration et l'application mobile : `docs/guide-essai.md`. Les codes SMS
s'affichent dans le journal de l'API (expéditeur « console », refusé en Production, D48).

Premier administrateur (D49) : créer un compte par l'application, puis
`dotnet run --project src/ServNova.Api -- admin:grant +2420XXXXXXXX permissions.manage users.manage`.

Vérifier : `GET /api/v1/health` répond `200 {"status":"ok"}` (l'adresse affichée au démarrage).

## Tests

```
dotnet test
```

Les tests d'intégration avec base de données (à partir de S1-T1) utilisent Testcontainers et demandent Docker.

## Configuration (variables d'environnement)

| Variable | Rôle | Défaut |
|---|---|---|
| `Cors__AllowedOrigins__0`, `__1`… | Origines navigateur autorisées (https, ou http sur localhost) ; une valeur invalide arrête le démarrage | aucune |
| `RateLimiting__Global__PermitLimit` / `WindowSeconds` | Limite globale par adresse client | 100 / 60 s |
| `RateLimiting__Strict__PermitLimit` / `WindowSeconds` | Limite des routes sensibles | 5 / 60 s |
| `Serilog__MinimumLevel__Default` | Niveau des journaux | Information |
| `OpenApi__Enabled` | Publier `/openapi/v1.json` hors Development | false |
| `ConnectionStrings__Default` | Base PostgreSQL | aucune |
| `Auth__SigningKey` | Clé HMAC des jetons d'accès, base64, 32 octets au moins (D47) ; obligatoire en Production | aléatoire hors Production |
| `Auth__SmsCodePepper` | Poivre des codes SMS, base64, 32 octets au moins (D48) ; obligatoire en Production | aléatoire hors Production |
| `Auth__PasswordIterations` | Itérations PBKDF2 (D46) | 210 000 |
| `Auth__LoginFailuresPerPhone` / `SmsPerPhonePerHour` | Limites par numéro (OP-38) | 5 par 15 min / 3 par heure |
| `Seed__OnStartup`, `Bootstrap__AdminPhone` | Développement seulement (D49, D67) | désactivés |

Les limites par numéro sont tenues en mémoire : la V1 tourne sur une seule instance de l'API.

Les erreurs sont en `application/problem+json` avec `code` et `traceId` ; le `traceId` est aussi dans chaque
ligne de journal de la requête. Aucun secret n'est dans le dépôt.

## Migrations de la base

Le modèle et les migrations sont dans `src/ServNova.Persistence` (D51). Les migrations ne s'appliquent jamais au démarrage de l'API.

```
dotnet tool install --global dotnet-ef        # une seule fois
dotnet ef migrations add NomDeLaMigration --project src/ServNova.Persistence
dotnet ef database update --project src/ServNova.Persistence   # avec ConnectionStrings__Default défini
```

Ajouter une migration ne se connecte pas à la base. Si `dotnet ef` réclame un projet de démarrage, ajouter `--startup-project src/ServNova.Persistence` (à confirmer au premier usage). Un test d'intégration échoue si le modèle change sans migration. Ne jamais modifier une migration déjà fusionnée.
