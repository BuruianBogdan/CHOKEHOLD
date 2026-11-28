# Texturi foto CC0

Texturile din acest folder vin de pe [ambientCG](https://ambientcg.com) și sunt sub licența CC0 (domeniu public). Le poți folosi și în jocuri comerciale, iar atribuirea nu e obligatorie.

Le-am descărcat la 2K și le-am convertit în formatul hărții, cu `Tools/Blender/k17_cc0_textures.py`:
- `<Set>_A.jpg` e culoarea, cu AO aplicat. Luminozitatea medie e cea a texturii procedurale vechi, pentru că materialele primesc nuanța din generator.
- `<Set>_N.jpg` e normal map-ul în format OpenGL, adică cel pe care îl folosește Unity.
- `<Set>_M.png` are în R gradul de metal și în A luciul (1 − rugozitate), la 1024 px.

`BlacksiteK17MapBuilder.Surfaces` folosește aceste fișiere în locul texturilor procedurale din folderul părinte. Le aplici din meniul **CHOKEHOLD > Map > Apply Surfaces**.

| Set | Material ambientCG | Unde e folosit |
|---|---|---|
| Concrete | Concrete030 | pereți interiori, cover, scări, acoperișuri |
| ConcreteDark | Concrete031 | pereți exteriori, socluri, coronamente |
| ConcreteFloor | Concrete042A | podele |
| Asphalt | Road012A | curte, drumuri |
| Gravel | Gravel040 | pietriș, pământ |
| CheckerPlate | DiamondPlate001 | platforme, rampe, trape |
| Steel | Metal032 | oțel, elemente ranforsate |
| PaintedMetal | PaintedMetal004, trecut în gri | uși, țevi, containere, grinzi |
| Plaster | Plaster002 | pereți moi, marcaje |
| Wood | Planks023A | baricade, peretele de lemn |
| LabTiles | Tiles107 | podeaua laboratorului |
