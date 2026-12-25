#!/usr/bin/env python3
"""Construit les fichiers de villes et de quartiers de docs/reference/seed (D92).

Source : Overture Maps, thème « divisions » (les lieux d'OpenStreetMap, licence ODbL) et, pour quelques
quartiers absents de cette couche, thème « places » : point médian des lieux dont l'adresse cite le quartier.
Aucun nom ni aucune coordonnée n'est écrit à la main : SELECTION ne fait que choisir des noms présents dans la
source (le script s'arrête si l'un d'eux n'y est pas), et chaque ligne garde l'identifiant de l'objet d'origine.

Usage (réseau vers le stockage public d'Overture, paquet pyarrow) :
  python docs/reference/tools/build_localities.py
"""
import csv
import math
import re
import statistics
import sys
import unicodedata
from pathlib import Path

RELEASE = "2026-12-16.0"
SEED = Path(__file__).resolve().parent.parent / "seed"
FIELDS = ["country_code", "city", "district", "latitude", "longitude", "coord_status", "source", "source_id"]

# Ville -> (nom dans la source, rayon de recherche des quartiers en km, quartiers retenus). Un quartier s'écrit
# « nom » ou « nom dans la source => nom affiché » quand la source a une coquille ou une casse à corriger.
SELECTION = {
    "CG": {
        "Brazzaville": ("Brazzaville", 20, """Makélékélé; Bacongo; Poto-Poto; Moungali; Ouenzé; Talangaï; Mfilou; Madibou; Djiri;
            Batignolles; Itatolo; Makabandilou; Moukondo; Moukoundzi-Ngouaka; Mpila; Nganga Lingolo; Nkombo;
            Plateau des 15 Ans => Plateau des 15 ans; Soukissa"""),
        "Pointe-Noire": ("Pointe-Noire", 20, """Lumumba; Loandjili; Ngoyo; Base Aéroport; Bissongo; Camp Sic Tié-Tié => Camp SIC Tié-Tié;
            Congo Malembé; Djinji; Fouks; KM4 => KM 4; La Poudrière; Losange; Loussala; Mahouata; Matendé; Mbota; Mpaka 120; Mpita;
            Ndaka Soussou; Nkouikou; OCH; Quartier Mouyondzi => Mouyondzi; Roc de Tchikobo; Roy; Saint-François; Siafoumou;
            Socoprise; Songolo; Tchiali; Tchimbamba Aviation => Tchimbamba; Tchiniambi; Vindoulou; Voungou"""),
        "Dolisie": ("Dolisie", 10, """Bacongo; Baloumbou; Bas Fleuri; Capable; Centre-ville; Congo Africain; Dimebeko; Gaïa; Kinguebe;
            Lissanga; Manganzi; Mbounda; Mont Fleuri; Mpassi-Ngolo; Petit Zanaga; Tahiti; Tsila"""),
        "Nkayi": ("Nkayi", 0, ""),
        "Ouesso": ("Ouésso", 0, ""),
        "Kintélé": ("Kintélé", 0, ""),
        "Oyo": ("Oyo", 0, ""),
        "Bétou": ("Bétou", 0, ""),
        "Gamboma": ("Gamboma", 0, ""),
        "Owando": ("Owando", 0, ""),
        "Impfondo": ("Impfondo", 0, ""),
        "Madingou": ("Madingou", 0, ""),
        "Sibiti": ("Sibiti", 0, ""),
        "Mossendjo": ("Mossendjo", 0, ""),
        "Djambala": ("Djambala", 0, ""),
        "Ewo": ("Ewo", 0, ""),
        "Kinkala": ("Kinkala", 0, ""),
    },
    "CM": {
        "Yaoundé": ("Communauté urbaine de Yaoundé", 18, """Ahala; Awae; Bastos; Biteng; Biyem-Assi; Briqueterie; Carrière; Centre Administratif => Centre administratif;
            Centre Commercial => Centre commercial; Cité Verte; École de Police; Éfoulan; Ékounou; Ékoumdoum; Élig-Dzoa; Élig-Éssono; Émana; Éssos => Essos; Étam-Bafia; Ététak; Étoa-Méki;
            Étoudi; Étoug-ébé => Étoug-Ébé; Fébé; Grand-Messa; Kondengui; Madagascar; Mbankolo; Melen; Mendong; Messa Angono; Messame-Ndongo; Mfandena; Mimboman; Mokolo;
            Mvan; Mvog-Ada; Mvog-betsi => Mvog-Betsi; Mvog-Mbi; Mvolye; Ngoa-Ékélé; Ngousso; Nkol-Ndongo; Nkolbisson; Nkolmesseng; Nkom-Kana; Nkomo; Nlongkak; Nsam; Nsimeyong;
            Obili; Obobogo; Odza; Oliga; Oyom-Abang; Quartier Fouda; Simbock; Tsinga"""),
        "Douala": ("Communauté urbaine de Douala", 18, """Akwa; Bali; Bassa; Beedi; Bépanda; Bessengue; Bois des Singes; Bojongo; Bonaberi; Bonadiwoto; Bonadoumbe; Bonamoussadi;
            Bonamouti; Bonanjo; Bonapriso; Bonateki; Bonendale 1; Bonendale 2; Brazzaville; Camp Yabassi; Cité Des Palmiers => Cité des Palmiers; Cité SIC; Congo; Deido; Denver; Kambo; Koto; Koumassi;
            Logbaba; Logbessou I; Logbessou II; Logpom; Mabanda; Madagascar; Makepe; Malangue; Ndobo; Ndogbati; Ndogbong; Ndoghem; Ndogpassi III; Ndogsimbi; Ndokoti; New Bell; New Deido; Ngangue; Ngwele;
            Nkolmbong; Nkolminta; Nkololoun; Nkomba; Nyalla Bassa => Nyalla; Nylon; Oyak; Sodiko; Village; Yassa; Youpwe"""),
        "Garoua": ("Communauté urbaine de Garoua", 9, "Bockle; Kourmi; Lainde; Nassarao; Ouro Bobbo; Poumpoumré"),
        "Maroua": ("Communauté urbaine de Maroua", 18, "Djarengol; Domayo; Dougoiwo; Harde; Makabaye; Meskine; Ouro Tchede; Palar; Zokok Laddeo"),
        "Bamenda": ("Communauté urbaine de Bamenda", 9, "Bamendankwe; Chomba; Mankon; Mulang; Musang; Nitop; Nkwen; Nsongwa; Ntamulung; Ntarinkon; Ntasen; Up Station"),
        "Ngaoundéré": ("Communauté urbaine de Ngaoundéré", 18, """Baladji; Bamyanga; Béka Hosséré; Bini; Camp Norvégien => Camp norvégien; Centre Administratif => Centre administratif;
            Centre Commercial => Centre commercial; Dang; Haoussa; Haut Plateau; Joli soir => Joli Soir; Lamidat; Madagascar; Maloumri; Mbideng; Ndelbé; Onaref; Petit Séminaire; Sabongari Gare; Troua Mala"""),
        "Kumba": ("Communauté urbaine de Kumba", 0, ""),
        "Bafoussam": ("Communauté Urbaine de Bafoussam", 9, "Banengo; Famla; Gouache; Kouogouo; Ndiangdam; Toket"),
        "Kousséri": ("Kousséri", 0, ""),
        "Bertoua": ("Communauté urbaine de Bertoua", 9, "Kano; Kpokolota; Tindamba"),
        "Limbe": ("Communauté urbaine de Limbé", 9, "Bota Land; Livanda; Wovia; Bonadikombo"),
        "Buea": ("Buea", 9, "Small-Soppo => Small Soppo"),
        "Nkongsamba": ("Communauté urbaine de Nkongsamba", 0, ""),
        "Ebolowa": ("Communauté urbaine d'Ebolowa", 9, "Elat; Mekalat; Ebolowa Si => Ebolowa-Si"),
        "Kribi": ("Communauté urbaine de Kribi", 9, "Mokolo; Mpango; Ngoyé Plage => Ngoyé; Petit Paris; Zaïre; Bwambé"),
        "Edéa": ("Edéa", 9, "Ntoumba"),
        "Dschang": ("Dschang", 9, "Apouh; Foléké; Fotetsa Fialah => Fotetsa; Keleng; Lefock; Mingmeto; Mingou; Ngui; Nteu; Siteu; Toutsang; Tsinbing"),
        "Foumban": ("Foumban", 9, "Manga; Manka; Njinka; Njissé"),
        "Mokolo": ("Mokolo", 0, ""),
        "Guider": ("Guider", 0, ""),
    },
}

# Quartiers sans objet dans la couche « divisions » : point médian des lieux dont l'adresse ou le nom les cite.
FROM_ADDRESSES = {
    ("CG", "Brazzaville"): ((15.1, -4.4, 15.4, -4.05), ["Centre-ville", "Diata"]),
    ("CG", "Pointe-Noire"): ((11.78, -4.9, 12.0, -4.65), ["Mvou-Mvou", "Tié-Tié", "Mongo-Mpoukou", "Centre-ville"]),
}
MIN_PLACES, MAX_SPREAD_KM = 8, 2.0


def key(text):
    plain = unicodedata.normalize("NFD", text or "").encode("ascii", "ignore").decode().lower()
    return re.sub("[^a-z0-9]", "", plain)


def km(lat1, lng1, lat2, lng2):
    p = math.pi / 180
    a = math.sin((lat2 - lat1) * p / 2) ** 2 + math.cos(lat1 * p) * math.cos(lat2 * p) * math.sin((lng2 - lng1) * p / 2) ** 2
    return 12742 * math.asin(math.sqrt(a))


def read(theme, columns, where):
    import os
    import pyarrow.dataset as ds
    import pyarrow.fs as fs
    store = fs.S3FileSystem(anonymous=True, region="us-west-2", proxy_options=os.environ.get("HTTPS_PROXY"))
    data = ds.dataset(f"overturemaps-us-west-2/release/{RELEASE}/{theme}/", filesystem=store, format="parquet")
    rows = data.to_table(columns=columns, filter=where).to_pylist()
    for r in rows:
        r["name"] = (r["names"] or {}).get("primary") or ""
        r["lat"] = (r["bbox"]["ymin"] + r["bbox"]["ymax"]) / 2
        r["lng"] = (r["bbox"]["xmin"] + r["bbox"]["xmax"]) / 2
    return rows


def osm_id(row):
    ids = [s["record_id"].split("@")[0] for s in row["sources"] if s["dataset"] == "OpenStreetMap" and s["record_id"]]
    return ids[0] if ids else None


def line(country, city, district, lat, lng, source, source_id):
    return dict(zip(FIELDS, [country, city, district, f"{lat:.4f}", f"{lng:.4f}", "verifie", source, source_id]))


def main():
    import pyarrow.compute as pc
    divisions = read("theme=divisions/type=division", ["id", "country", "subtype", "class", "names", "bbox", "sources", "population"],
                     pc.field("country").isin(list(SELECTION)))
    missing = []
    for country, cities in SELECTION.items():
        rows = [r for r in divisions if r["country"] == country and osm_id(r)]
        city_lines, district_lines = [], []
        for city, (source_name, radius, names) in cities.items():
            rank = {"city": 0, "town": 1}
            found = sorted((r for r in rows if r["subtype"] == "locality" and r["class"] in rank and r["name"] == source_name), key=lambda r: rank[r["class"]])
            if not found:
                missing.append(f"{country} {city}")
                continue
            centre = found[0]
            city_lines.append(line(country, city, "", centre["lat"], centre["lng"], "openstreetmap", osm_id(centre)))
            for entry in filter(None, (n.strip() for n in names.replace("\n", " ").split(";"))):
                wanted, _, shown = (p.strip() for p in entry.partition("=>"))
                near = [r for r in rows if key(r["name"]) == key(wanted) and r["class"] != "city" and km(centre["lat"], centre["lng"], r["lat"], r["lng"]) <= radius]
                # A place mapped as a quarter first, then the closest.
                near.sort(key=lambda r: ("hood" not in r["subtype"], km(centre["lat"], centre["lng"], r["lat"], r["lng"])))
                if not near:
                    missing.append(f"{country} {city} / {wanted}")
                    continue
                district_lines.append(line(country, city, shown or wanted, near[0]["lat"], near[0]["lng"], "openstreetmap", osm_id(near[0])))
            if (country, city) in FROM_ADDRESSES:
                (west, south, east, north), extra = FROM_ADDRESSES[country, city]
                box = (pc.field("bbox", "xmin") > west) & (pc.field("bbox", "xmax") < east) & (pc.field("bbox", "ymin") > south) & (pc.field("bbox", "ymax") < north)
                places = read("theme=places/type=place", ["id", "names", "bbox", "addresses"], box)
                for name in extra:
                    points = [(p["lat"], p["lng"]) for p in places
                              if key(name) in key(p["name"]) or any(key(name) in key((a or {}).get("freeform")) for a in p["addresses"] or [])]
                    lat, lng = (statistics.median(v) for v in zip(*points)) if points else (0, 0)
                    spread = statistics.median(km(lat, lng, *p) for p in points) if points else 99
                    if len(points) < MIN_PLACES or spread > MAX_SPREAD_KM:
                        print(f"écarté : {city} / {name} ({len(points)} lieux, dispersion {spread:.1f} km)")
                        continue
                    district_lines.append(line(country, city, name, lat, lng, "overture-places", f"mediane de {len(points)} lieux"))
        stem = {"CG": "congo", "CM": "cameroon"}[country]
        for suffix, lines in (("localities", city_lines), ("districts", sorted(district_lines, key=lambda r: (r["city"], key(r["district"]))))):
            keys = [(r["city"], key(r["district"])) for r in lines]
            assert len(keys) == len(set(keys)), f"doublon dans {stem}-{suffix}"
            with open(SEED / f"{stem}-{suffix}.csv", "w", encoding="utf-8", newline="") as f:
                writer = csv.DictWriter(f, FIELDS, lineterminator="\n")
                writer.writeheader()
                writer.writerows(lines)
            print(f"{stem}-{suffix}.csv : {len(lines)} lignes")
    if missing:
        sys.exit("Absents de la source : " + " ; ".join(missing))


if __name__ == "__main__":
    main()
