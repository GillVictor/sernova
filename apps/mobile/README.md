# apps/mobile : application Flutter ServNova

Client et prestataire dans la même application (D26).

## Lancer
```
flutter pub get
# Sans backend : données factices (aucun appel réseau)
flutter run --dart-define=USE_FAKE_API=true
# Avec l'API (HTTPS obligatoire, sauf localhost en développement)
flutter run --dart-define=API_BASE_URL=https://api.exemple.cg/api/v1
```
Options : `DEFAULT_COUNTRY_CODE` (défaut `CG`).

Essai contre le backend local (voir `docs/guide-essai.md`) :
```
# navigateur (Chrome) : HTTP autorisé pour localhost en mode debug seulement
flutter run -d chrome --web-port 8080 --dart-define=API_BASE_URL=http://localhost:5080/api/v1
# téléphone Android branché en USB : `adb reverse tcp:5080 tcp:5080`, puis la même adresse
# émulateur Android : http://10.0.2.2:5080/api/v1
```
Un numéro du Congo peut se saisir sans indicatif (`06 123 45 67` devient `+242061234567`).

Navigation : barre verticale à droite ; les deux boutons Client / Prestataire en haut de la barre
n'apparaissent que si le profil prestataire du compte est actif (EP-009).
```
flutter run --dart-define=USE_FAKE_API=true                                  # prestataire actif : boutons visibles
flutter run --dart-define=USE_FAKE_API=true --dart-define=FAKE_PROVIDER_ACTIVE=false   # client simple : pas de boutons
```
Pour ajouter une page à un menu : voir `lib/shell/destinations.dart`.

Connexion (FR-01, tranche 1) : avec l'API (`API_BASE_URL`), l'application affiche l'écran de connexion
(EP-004) ; le jeton d'accès est renouvelé automatiquement (EP-005) et le bouton de déconnexion est en bas
du menu (EP-006). Le jeton de rafraîchissement est conservé dans le stockage sécurisé de l'appareil
(Keychain / Keystore, D31) : la session survit à un redémarrage. Android : `minSdk` 24 et sauvegarde
automatique désactivée (`allowBackup=false`).

Espace prestataire (développement) :
```
flutter run --dart-define=USE_FAKE_API=true --dart-define=START=provider
# avec l'API, sans écran de connexion : --dart-define=DEV_ACCESS_TOKEN=<jeton> (debug seulement, ignoré en release)
```

## Tester
```
flutter analyze && flutter test
# contre une API qui tourne (compte existant et vérifié) : test/live
LIVE_API_BASE_URL=http://localhost:5080/api/v1 LIVE_PHONE=+242060000001 LIVE_PASSWORD=... flutter test test/live
```

## Règles
- Seules les routes de `docs/reference/api-contract.xlsx` sont appelées (voir `lib/core/api/routes.dart`).
- Textes affichés : `assets/i18n/fr.json` (jamais en dur dans les widgets). Chaque champ de saisie a une infobulle d'aide (`HelpTooltip`).
- Montants : entiers en plus petite unité + devise ISO 4217 (`Money`).
