# Correspondance des noms : dictionnaire (français) vers code (anglais)

Règle D41 : le code, les identifiants, les tables et les colonnes sont en anglais ; les valeurs d'énumération restent celles du dictionnaire (`Actif`, `Fixe`, `N2`), telles quelles dans l'API et en base. Ce fichier est la seule source des noms : un nom qui n'y figure pas est un point ouvert (`docs/open-points.md`), pas une initiative. L'architecte ajoute la section des classes d'une tâche avant son démarrage.

## 1. Règles
- Schémas PostgreSQL (D40) : `accounts`, `catalog`, `matching`, `transactions`, `payments`, `notifications`, `platform` (tables transverses).
- Tables : pluriel en `snake_case` ; ressource de la feuille Glossaire du contrat quand elle existe (`users`, `providers`, `offers`, `items`, `slots`, `requests`, `proposals`, `transactions`, `deliveries`, `payments`, `reviews`, `disputes`, `conversations`, `messages`, `notifications`, `categories`, `locations`, `evidence`, `files`, `verifications`).
- Colonnes : `snake_case` du nom anglais ; clé étrangère `<entité>_id` (`user_id`) ; clé primaire `id` (UUID v7) ; booléens sans préfixe (`active`, `phone_verified`) ; instants `<verbe>_at` en `timestamptz` ; dates sans heure `<nom>_on` en `date` ; montants en deux colonnes `<nom>_amount`, `<nom>_currency` (voir S1-T1).
- Mots réservés de SQL à éviter : `order` devient `sort_order`, `user` devient `account` dans un nom composé (`users` au pluriel reste permis).
- Dans l'API (JSON), les champs sont en `camelCase` (feuille Schémas) ; dans le code C#, en `PascalCase`.

## 2. Mots récurrents
| Français | Anglais | Français | Anglais |
|---|---|---|---|
| creeLe | `created_at` | modifieLe | `updated_at` |
| utilisateur | `user` | prestataire | `provider` |
| client | `client` | statut | `status` |
| nom, nomAffiche | `name`, `display_name` | description | `description` |
| telephone | `phone` | courriel | `email` |
| langue | `language` | pays | `country` |
| ville | `city` | quartier | `district` |
| prix | `price` | montant | `amount` |
| devise | `currency` | niveau | `level` |
| ordre | `sort_order` | actif | `active` |
| expireLe | `expires_at` | utiliseLe | `used_at` |
| empreinte | `hash` | essais | `attempts` |

## 3. Classes et tables (toutes les classes, au niveau de la table)
| Module du dictionnaire | Schéma | Classe → table |
|---|---|---|
| Comptes et localisation | `accounts` | Pays → `countries`, Localite → `locations`, Utilisateur → `users`, Permission → `permissions` (+ `user_permissions`), ProfilPrestataire → `providers` (+ `provider_categories`), Verification → `verifications`, RefreshToken → `refresh_tokens`, CodeSms → `sms_codes` |
| Catalogue | `catalog` | Categorie → `categories`, DefinitionAttribut → `attribute_definitions`, ValeurAttribut → `attribute_values`, Offre → `offers`, Article → `items`, Creneau → `slots` |
| Mise en relation | `matching` | Demande → `requests`, Proposition → `proposals`, Conversation → `conversations`, Message → `messages` |
| Transaction | `transactions` | Transaction → `transactions`, LigneTransaction → `transaction_lines`, ConditionsFigees → `frozen_terms`, HistoriqueStatut → `status_history`, Justificatif → `evidence`, Livraison → `deliveries` |
| Paiement et clôture | `payments` | Paiement → `payments`, Reversement → `payouts`, Evaluation → `reviews`, Litige → `disputes`, EvenementWebhook → `webhook_events` |
| Notification et supervision | `notifications` | Notification → `notifications`, JetonAppareil → `device_tokens` |
| Transverse | `platform` | JournalAction → `action_log`, Fichier → `files`, ParametrePlateforme → `parameters` |

JournalAction est rangée dans `platform` et non dans `notifications` : tous les modules l'écrivent (D40).

## 4. Détail des attributs (ajouté tâche par tâche)
### S1-T1
Colonnes communes de toute entité : `id`, `created_at`, `updated_at` (créées par la classe de base, pas redéclarées).

JournalAction → `platform.action_log` (ajout seul) :
| Attribut | Colonne | Type |
|---|---|---|
| acteur | `actor_id` | `uuid`, nul = système |
| action | `action` | `varchar(60)`, forme `domaine.verbe` |
| objetType | `object_type` | `varchar(40)` |
| objetId | `object_id` | `varchar(36)` |
| date | `occurred_at` | `timestamptz` |
| details | `details` | `jsonb`, 2000 caractères au plus |
| adresseIp | `ip_address` | `varchar(45)` |

### S1-T2
Pays → `accounts.countries` :
| Attribut | Colonne | Type |
|---|---|---|
| code | `code` | `char(2)`, unique, ISO 3166-1 alpha-2 |
| nom | `name` | `varchar(80)` |
| devise | `currency` | `char(3)`, ISO 4217 |
| indicatifTelephone | `phone_prefix` | `varchar(5)`, par exemple `+242` |
| actif | `active` | `boolean`, défaut vrai |

Localite → `accounts.locations` :
| Attribut | Colonne | Type |
|---|---|---|
| pays | `country_id` | `uuid`, clé étrangère vers `countries` |
| ville | `city` | `varchar(80)` |
| quartier | `district` | `varchar(80)`, nul = niveau ville |
| latitude | `latitude` | `numeric(9,6)`, contrainte −90 à 90 |
| longitude | `longitude` | `numeric(9,6)`, contrainte −180 à 180 |
| villeCle | `city_key` | `varchar(80)`, calculée (voir plan S1, T2) |

Contrainte : unique (`country_id`, `city`, `district`) avec `NULLS NOT DISTINCT` ; index sur (`country_id`, `city_key`). Dans l'API, `countryCode` (feuille Schémas, objet `location`) est le `code` du pays.

