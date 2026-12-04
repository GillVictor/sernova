# Données de départ

`congo-localities.csv` : dix villes au niveau ville (colonne `district` vide). Les coordonnées sont indicatives : la tâche S1-T2 doit les vérifier ou les compléter (GeoNames ou OpenStreetMap) et passer `coord_status` à `verifie`. Les quartiers de Brazzaville et de Pointe-Noire seront ajoutés dans un fichier séparé `congo-districts.csv` (même format, colonne `district` renseignée) quand la liste sera fournie.
Les noms sont conservés avec leurs accents ; la recherche utilise la clé normalisée `villeCle` (minuscules, sans accents ni tirets).

`countries.csv` : le pays de lancement (code, nom, devise, indicatif, actif). Une seule ligne, le Congo, tant qu'OP-41 n'est pas tranché ; le Sénégal (XOF, +221) s'ajoutera avec son propre fichier de localités s'il est retenu. À charger avant les localités.

`permissions.csv` : les dix permissions d'administration du contrat (code, description), à charger par S1-T5 ; le chargement est rejouable (mise à jour de la description, aucun doublon).
