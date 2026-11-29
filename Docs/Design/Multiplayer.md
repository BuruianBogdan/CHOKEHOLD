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

## Ce nu e încă în rețea (pasul următor)

- **Spectatorul.** După moarte rămâi pe loc și te uiți în jur, ca până acum.
- **Economia și cumpărarea.** Banii se calculează încă local, pe fiecare calculator. Kill-ul se numără
  imediat la cel care trage.
- **Signal Jammer-ul și pregătirea apărătorilor** (baricade, întăriri).
- **Grenadele ca obiecte.** O grenadă se vede doar la cel care o aruncă, dar damage-ul ei trece prin server.
  Fumul și flash-ul nu se văd încă la ceilalți.
- **Ușile** (deschis sau închis) și baricadele puse în pregătire.
- **Ecranele de meniu, lobby și rezultate.**

## Fișiere

- `Scripts/Networking/NetworkSession.cs`: pornirea host / client, linia de comandă, mesajele de stare,
  camera de așteptare și jurnalul de test (`-netlog`).
- `Scripts/Networking/NetworkPlayer.cs`: jucătorul în rețea (echipă, spawn, poza, arma, copia locală).
- `Scripts/Networking/NetworkRoundState.cs`: starea rundei de pe server.
- `Scripts/Networking/NetworkCombat.cs`: damage-ul prin server (`Health.Router`).
  Stă pe prefab-ul `MatchState`, creat de server la pornire.
- `Scripts/Editor/NetworkSetup.cs`: pregătește scena (**CHOKEHOLD → Network → Setup Multiplayer**).
  Generatorul hărții îl apelează la final.
