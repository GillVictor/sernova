# Données de départ

`congo-localities.csv` (17 villes), `congo-districts.csv` (74 quartiers), `cameroon-localities.csv` (20 villes), `cameroon-districts.csv` (203 quartiers) : une ligne par lieu, avec son centre. Source : Overture Maps, version 2026-12-16.0, thème « divisions » et lieux, données © les contributeurs d'OpenStreetMap sous licence ODbL (la mention doit rester sur la carte et suivre toute diffusion de ces fichiers). `source_id` renvoie à l'objet d'origine et `coord_status` vaut `verifie` quand le point vient de la source.
La sélection et les contrôles sont dans `docs/reference/tools/build_localities.py`, qui régénère les fichiers. Un lieu aux points trop rares ou trop dispersés est écarté (Mongo-Mpoukou). Un lieu manquant s'ajoute par EP-092.
Les noms sont conservés avec leurs accents ; la recherche utilise la clé normalisée `villeCle` (minuscules, sans accents ni tirets). Rejouer le chargement ajoute les lieux manquants et met à jour les coordonnées, sans doublon.

`countries.csv` : les pays ouverts (code, nom, devise, indicatif, opérateurs Mobile Money séparés par `;`), Congo et Cameroun (D92). À charger avant les localités.

`permissions.csv` : les dix permissions d'administration du contrat (code, description), à charger par S1-T5 ; le chargement est rejouable (mise à jour de la description, aucun doublon).
