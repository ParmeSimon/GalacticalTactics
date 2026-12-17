# Pilote humain (intro, plan S4a)

`pilote_mpfb.blend` : humain réaliste (homme ~35 ans) avec rig `game_engine`, peau MakeHuman
« middleage caucasian male » (SSS, matériau « enhanced skin » de MPFB), yeux « brown », sourcils
`eyebrow001`, cils `eyelashes01`, combinaison `male_worksuit01` (recolorée en combinaison de vol par
`intro_cinematic.py`). Textures empaquetées dans le .blend (combinaison réduite à 1024 px).
Le casque, la visière, le col, le harnais et la verrière sont modélisés par `intro_cinematic.py`.

Régénération : `make_pilot_human.py` (voir l'en-tête du script ; il faut l'extension MPFB et les
« system assets » MakeHuman extraits dans le dossier de données de MPFB).

## Sources et licences

| Élément | Source | Licence |
|---|---|---|
| Générateur MPFB 2.0.18 (extension Blender, sert seulement à produire le fichier) | https://extensions.blender.org/add-ons/mpfb/ | GPL-3.0-or-later (le code) ; **les personnages produits sont CC0** (FAQ MakeHuman / MPFB) |
| Maillage de base, cibles de morphologie, rig `game_engine`, matériau « enhanced skin » | inclus dans MPFB 2.0.18 | CC0 1.0 |
| Peau, yeux, sourcils, cils, combinaison `male_worksuit01` | MakeHuman system assets : https://files.makehumancommunity.org/asset_packs/makehuman_system_assets/makehuman_system_assets_cc0.zip (page : https://static.makehumancommunity.org/assets/assetpacks/makehuman_system_assets.html) | CC0 1.0 (chaque asset est marqué « CC0 » sur la page du pack) |

Références : https://github.com/makehumancommunity/mpfb2/blob/master/LICENSE.md (section C : « The base
mesh and proxies, Targets and modifiers, Textures, Clothes, Rigs, poses and expressions [...] have been
released under CC0 1.0 Universal ») ; chaque fichier d'asset du pack système porte l'en-tête « This asset
was explicitly released as CC0 in september 2020 ».

CC0 : aucune attribution requise. Mention de courtoisie : « Personnage créé avec MakeHuman / MPFB
(makehumancommunity.org) ».
