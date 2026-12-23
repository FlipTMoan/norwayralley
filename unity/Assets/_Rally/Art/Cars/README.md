# Car models

One folder per car: `<car-name>/` with the model file (GLB/glTF or FBX),
its textures and a `LICENSE.txt` carrying the licence and attribution line.
Only CC0 or CC BY models go here (the files are public in this repo); see
`unity/docs/car-models.md` for the vetted list and the excluded ones.

| Folder | Model | Licence | Credit line |
|---|---|---|---|
| `911-turbo-930-improved/` | 911 TURBO 930_Improved (FBX) | CC BY 4.0 | Porsche 911 (930) Turbo 1975 by Lexyc16, improved by Wolf Hal (WolfGames36), CC BY 4.0 |
| `porsche-911/` | Porsche 911 (1970s) (FBX) | CC BY 4.0 | Porsche 911 by WoTiger (Philipp Busse), CC BY 4.0 |
| `porsche-911-32-carrera-coupe/` | Porsche 911 3.2 Carrera Coupe 1986 (FBX) | CC BY 4.0 | Porsche 911 3.2 Carrera Coupe by cepela, CC BY 4.0 |
| `volvo-240-styled-sedan-car-downloadable/` | Volvo 240 GL + Turbo (FBX) | CC BY 4.0 | Volvo 240 styled sedan by Libau Media, CC BY 4.0 |
| `placeholder-mv6-83-low-poly-model/` | Placeholder MV6 '83, generic Group B (FBX) | CC BY 4.0 | Placeholder MV6 '83 by Daniel Zhabotinsky, CC BY 4.0 |
| `low-poly-1980-porsche-911-turbo/` | Low Poly 1980 Porsche 911 Turbo (.blend only: export to FBX) | CC BY 4.0 | Low Poly 1980 Porsche 911 Turbo by 3DShinobi, CC BY 4.0 |
| `ford-ranger-offroad/` | Ford Ranger Offroad (FBX, 62 k faces) | CC BY 4.0 | Ford Ranger Offroad by CursedCrown, CC BY 4.0 |
| `off-road-4x4-racer-with-4-different-skins/` | Off Road 4X4 racer, Baja Bug (FBX, skin TXTR4) | CC BY 4.0 | Off Road 4X4 racer by duanesmind, CC BY 4.0 |
| `buggy-type-736/` | Buggy type 736, Skoda 736 beach buggy (FBX, PBR) | CC BY 4.0 | Buggy type 736 by Andre_rmntc, CC BY 4.0 |
| `lamborghini-aventador-svj/` | Lamborghini Aventador SVJ LowPoly (GLB, 145 k triangles, simplified to an OBJ of 39.5 k by `unity/Tools/cars/simplify_aventador.py`; badges and lettering removed, our own number plate and dials) | CC BY 4.0 | Lamborghini Aventador SVJ LowPoly by Nieve5677, CC BY 4.0, modified |
| `renault-5-turbo/` | Renault 5 Turbo Low Poly (GLB, 15.7 k triangles; `prepare_renault5.py`: logo out, glass, cabin and plates added) | CC BY 4.0 | Renault 5 Turbo Low Poly by Cosmo (Cosmo_312), CC BY 4.0, modified |
| `audi-quattro-s1/` | Audi Quattro S1 (GLB, 46.6 k triangles, one mesh; `prepare_quattro.py`: wheels separated, 38.5 k with the cabin, sponsor and maker lettering painted over, cabin added) | CC BY 4.0 | Audi Quattro S1 by TonyWony, CC BY 4.0, modified |
| `ferrari-testarossa/` | Ferrari Testarossa 84 Low Poly (GLB, 31.2 k triangles; `prepare_testarossa.py`: hidden parts, badges and lettering out, 23 k) | CC BY 4.0 | Ferrari Testarossa 84 Low Poly by kekomag, CC BY 4.0, modified |
| `lancia-stratos/` | Lancia Stratos HF - Rally - Alitalia Livery (GLB, 115.6 k triangles; `prepare_stratos.py`: wheels separated, 38 k, names and logos painted over) | CC BY 4.0 | Lancia Stratos HF - Rally - Alitalia Livery by James Slater, CC BY 4.0, modified |

Each folder has a `LICENSE.txt` with the same line. Archives (`*.zip`,
`*.rar`) are gitignored: unpack, commit the model files only.

The game prefabs are built by `Editor/CarGarageBuilder.cs` (see unity/README.md, Cars). Historical note for the first car:
after import: set the model scale so the wheelbase matches `CarSpec`
(Porsche 2.45 m), make a prefab with the body mesh under `Body`, the four
wheels under `WheelFL/FR/RL/RR`, and assign it to `CarController` (slots are
documented in `Runtime/Vehicle/CarController.cs`).
