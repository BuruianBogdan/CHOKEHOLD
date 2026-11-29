# Acepini (grenada cu ace)

Utilitar nou, pe lângă smoke, flash și molotov. Când explodează, aruncă un nor de ace fine în jur. Acele care te nimeresc te orbesc pe partea din care au venit, adică cam jumătate din ecran. Cealaltă parte rămâne curată, așa că poți juca mai departe, doar că ești „chior” pe o parte.

## Cum se joacă

| Proprietate | Valoare de pornire |
|---|---|
| Preț | 300 |
| Câte poți căra | 1 |
| Fitil | 1,4 s (ca la flash) |
| Raza acelor | 9 m. Acele sunt hitscan, cu linie de vedere de la grenadă la cap sau torace. |
| Ace aruncate | 24, în toate direcțiile, cu puțină împrăștiere |
| Damage | 4 pe ac, maxim 20. Nu omoară, doar orbește. |
| Durata orbirii | 5,5 s la un ac, crește la 6,5 s la 6 ace sau mai multe (cât durează scosul acului). Ultimele 1,2 s se retrage treptat. |
| Friendly fire | Orbește și coechipierii, ca flash-ul, dar fără damage. |

- **Partea orbită** e partea camerei din care au venit acele. Dacă vin din dreapta, se întunecă dreapta. Dacă vin din față, se întunecă partea ochiului mai apropiat de grenadă. Dacă vin din spate, efectul e doar slab, pe margini.
- **Contra:** dacă te întorci cu spatele la grenadă sau stai după un perete, nu te nimerește. Un scut sau o cască grea ar putea opri câteva ace (idee pentru mai târziu).
- **Diferența față de flash:** flash-ul te orbește complet, dar scurt. Acele te orbesc pe jumătate, dar mai mult timp. Le folosești când vrei ca inamicul să nu vadă o parte a camerei, de exemplu când intri pe ușa din stânga lui.

## Cum arată efectul (după schița ta)

- Partea orbită nu e un dreptunghi negru. Granița e curbată: pe linia ochilor, zona vizibilă e mai lată, iar sus și jos întunericul intră mai mult spre centru. Așa e și câmpul real al ochiului, umbrit de nas.
- **Crucea rămâne vizibilă.** Granița trece pe lângă centru, nu peste el.
- Partea lovită e neagră complet. Pe linia ochilor întunericul ajunge până lângă centru (53% din ecran rămâne vizibil), iar sus și jos acoperă 60% din ecran.
- Marginea e estompată pe 6% din ecran, are o dungă subțire roșie-închisă (sânge în pleoapă) și tremură ușor, ca o pleoapă. Și partea încă vizibilă se întunecă treptat spre graniță, cu până la 60%.
- La impact: un flash roșu scurt pe partea aceea, câteva fire subțiri, ca niște capilare, care pornesc din margine, și un șuierat în urechea din partea aceea, cu sunetul înfundat.
- La final, întunericul se retrage spre marginea ecranului, nu se stinge dintr-o dată.

## Scosul acului (animația)

Mâna de pe partea lovită urcă la ochi cât partea aceea e neagră și prinde acul între degetul mare și arătător. Exact când vederea începe să revină, trage acul afară, ți-l arată o clipă în fața ochilor și îl aruncă cu un bobârnac, ca pe o scobitoare. Acul zboară spre partea lovită, învârtindu-se.

- Lovit pe stânga: mâna stângă lasă arma, iar arma rămâne în dreapta. Lovit pe dreapta: arma coboară cât lucrează mâna dreaptă și nu poți trage.
- Animația e automată și durează cât orbirea, deci nu adaugă timp pierdut. Componenta: `NeedlePull`; poza de ciupit e în `FirstPersonArms.SetPinch`.

## Implementare în Unity (plan)

- `NeedleGrenade` reutilizează aruncarea și fitilul de la flash. La explozie aruncă raze spre cap și torace pentru fiecare jucător din rază și numără acele care au nimerit.
- `NeedleBlindEffect` stă pe camera FP. Primește partea (`side = ±1`), câte ace au nimerit și ora impactului.
- Un shader full-screen URP calculează masca pe fiecare pixel. Coordonatele `x` și `y` sunt ecranul, de la 0 la 1; `x` e oglindit după parte:
  - `limita(y) = 0,40 + 0,13 · (1 − (2y − 1)²)` dă granița curbată, mai lată pe mijloc;
  - `mască = smoothstep(limita, limita + 0,06, x + zgomot · 0,01)`.
- Durata și forța vin din numărul de ace. La final, `limita` crește spre 1, ca întunericul să se retragă spre margine.
- Pe rețea, serverul decide câte ace au nimerit și din ce parte. Clientul doar desenează efectul.
