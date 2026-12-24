# Test de charge (critère de performance du mémoire)

Critère (Tableau 14) : recherche (EP-035) et fiche d'une offre (EP-037) en 2 s au plus pour 95 % des
requêtes, avec 50 utilisateurs simulés. Script sans dépendance (Node 22) : `search-load.mjs`.

```
# 1. Plateforme complète, limites de débit relevées pour ce seul passage (tout part d'une même adresse)
#    PowerShell : $env:GLOBAL_PERMIT_LIMIT="100000"; $env:STRICT_PERMIT_LIMIT="10000"; docker compose up -d --build
GLOBAL_PERMIT_LIMIT=100000 STRICT_PERMIT_LIMIT=10000 docker compose up -d --build
# 2. Passage : 50 utilisateurs, 60 s, catalogue complété à 1 000 offres par le prestataire de démonstration
node backend/tests/Load/search-load.mjs --users 50 --seconds 60 --offers 1000 --out charge.json
# 3. Revenir aux limites normales
docker compose up -d
```

Chaque utilisateur enchaîne une recherche tirée au hasard (texte, catégorie, ville, tri), puis la fiche
d'une offre trouvée, avec une pause de 0,5 à 1,5 s. Le script s'arrête avec le code 1 si le critère
n'est pas atteint ou si une requête échoue. Résultats consignés : `docs/recette.md`.
