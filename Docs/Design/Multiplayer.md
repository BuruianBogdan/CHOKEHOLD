# Multiplayer — fundația

Rețeaua folosește **Netcode for GameObjects 2.14** cu **Unity Transport**, în topologie host + clienți
(unul dintre jucători e și serverul). E un prototip de rețea, nu încă netcode competitiv: fără lag
compensation și fără validarea mișcării pe server.

## Cum pornești

| Ce | Cum |
|---|---|
| Joc singur | Pornești normal. Ești host-ul și singurul jucător, totul merge ca înainte |
| Host | `CHOKEHOLD.exe -host` (implicit). Ascultă pe portul UDP **7777** |
| Client | `CHOKEHOLD.exe -join 192.168.1.20` (adresa host-ului) |
| Alt port | `-port 7800`, la host și la client |
| În editor | Meniul **CHOKEHOLD → Network**: `Play As Host` sau `Play As Client (127.0.0.1)` |

Ca să joci cu un prieten prin internet, host-ul trebuie să deschidă portul UDP 7777 în router și în
Windows Firewall. În rețeaua locală (LAN) e suficientă adresa IP locală a host-ului.

Test pe același calculator: pornești un build ca host, apoi editorul cu `Play As Client (127.0.0.1)`.

## Ce se sincronizează acum

| Sistem | Cum |
|---|---|
| Jucătorii | Fiecare client primește prefab-ul `Prefabs/Network/Player` la conectare (maximum 10 jucători) |
| Echipa | O alege serverul: primul jucător ia echipa host-ului, următorii merg în echipa cu mai puțini oameni |
| Spawn | Serverul alege locul de spawn al echipei și îl trimite proprietarului |
| Mișcarea | Proprietarul își mișcă jucătorul și trimite poziția și rotația (`NetworkTransform`, autoritate la proprietar) |
| Corpul de la persoana a treia | Ceilalți văd modelul echipei, animat: mers, privire în sus și în jos, ghemuit, lean, săritură, scară |
| Arma din mână | Ceilalți văd arma pe care o ține fiecare |
| Runda | Serverul conduce runda; clienții primesc faza, timpul, runda, scorul și câștigătorul (`MatchState`) |
| Respawn | La runda nouă serverul trimite fiecărui client locul de respawn, iar copiile celorlalți revin la viață |
| Damage | Orice damage trece prin server: gloanțe, cuțit, grenade, foc, cădere. Clientul trimite cererea, serverul o verifică și o aplică, apoi trimite tuturor viața nouă |
| Moartea | Se întâmplă la fel pe toate calculatoarele. Eliminarea unei echipe (pe server) termină runda pentru toți |
| Tinte și pereți | Țintele de antrenament și pereții care se sparg primesc damage tot prin server |
| Focul celorlalți | Vezi animația de tragere, auzi arma din poziția lor și vezi impactul glonțului |
| Signal Jammer | Cine ține [F] trimite serverului începutul, renunțarea și terminarea. Serverul verifică echipa, faza, distanța și durata, apoi trimite tuturor ce jammer e pornit și cine îl pornește sau oprește |
| Bani | Îi calculează serverul pe copia fiecărui jucător: kill-uri, rundă câștigată sau pierdută, jammer. Fiecare își vede doar banii lui |
| Cumpărare | Arma sau grenada se cere serverului. Serverul verifică timpul, zona de spawn, echipa și banii, scade banii și trimite arma |
| Spectator | După moarte, la 2 s, camera urmărește un coechipier în viață. Click stânga sau dreapta trece la altul |
| Uși | Serverul deschide sau închide ușa pentru toți (cine apasă trebuie să fie la cel mult 6 m) |
| Pregătirea apărătorilor | Întăririle și baricadele apar la toți (serverul verifică că ești apărător și în viață). Fiecare apărător are bugetul lui |
| Grenade | Aruncarea se trimite tuturor și fiecare calculator simulează grenada: fum, flash, foc, ace. Damage-ul îl dă doar grenada celui care a aruncat-o, prin server |

Pe calculatorul tău, copia altui jucător nu are cameră, mâini FP sau UI. Are doar corpul, cu
hitbox-urile și capsula, deci jucătorii se ciocnesc între ei.

### Cum se decide o lovitură

Lovitura o calculează cel care trage, după ce vede pe ecranul lui. Serverul face doar verificări de
bun-simț:
- damage-ul are o valoare normală (maximum 500);
- cel care trage e conectat și în viață;
- meciul nu s-a terminat;
- ținta e la cel mult 250 m.

E modelul „favor the shooter”: lovitura care ți se pare bună pe ecran chiar lovește. Nu e încă un
anti-cheat: un client modificat ar putea trimite lovituri false.

## Limite cunoscute

- **Intrarea în mijlocul meciului.** Cine intră după ce s-au deschis uși, s-au pus baricade sau s-au spart
  pereți nu primește starea lor până la runda următoare (atunci harta se reface pentru toți).
- **Grenadele.** Traiectoria e simulată pe fiecare calculator, deci poate diferi foarte puțin între ei.
  Damage-ul vine numai din simularea celui care a aruncat.
- **Muniția și reîncărcarea** rămân la client. Serverul verifică doar damage-ul, nu numărul de gloanțe.
- **Ecranele de meniu, lobby, scoreboard și rezultate** nu există încă (pasul următor din plan).

## Fișiere

- `Scripts/Networking/NetworkSession.cs`: pornirea host / client, linia de comandă, mesajele de stare și
  opțiunile de test (`-netlog`, `-testwalk`, `-testplant`).
- `Scripts/Networking/NetworkPlayer.cs`: jucătorul în rețea (echipă, spawn, poza, arma, copia locală).
- `Scripts/Networking/NetworkRoundState.cs`: starea rundei de pe server.
- `Scripts/Networking/NetworkCombat.cs`: damage-ul prin server (`Health.Router`) și recompensa pe kill.
- `Scripts/Networking/NetworkJammer.cs`: obiectivul.
- `Scripts/Networking/NetworkWorld.cs`: uși, întăriri, baricade, grenade.
- `Scripts/Networking/NetworkIds.cs`: numerotarea obiectelor din scenă, la fel pe toate calculatoarele.
- `Scripts/Gameplay/SpectatorCamera.cs`: vederea de sus până te conectezi și spectatorul după moarte.

`NetworkRoundState`, `NetworkCombat`, `NetworkJammer` și `NetworkWorld` stau pe prefab-ul `MatchState`,
creat de server la pornire.
- `Scripts/Editor/NetworkSetup.cs`: pregătește scena (**CHOKEHOLD → Network → Setup Multiplayer**).
  Generatorul hărții îl apelează la final.
