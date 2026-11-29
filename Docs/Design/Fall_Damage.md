# Fall damage

Căderile mari dor. Damage-ul depinde de viteza cu care lovești solul, deci de înălțimea de la care cazi
(inclusiv saltul de dinainte), nu de distanța pe orizontală.

## Formula

- Până la **14,7 m/s** la impact (cam 5,3 m de cădere liberă) aterizarea nu doare.
- La **26 m/s** (cam 16,6 m de cădere) aterizarea omoară.
- Între ele damage-ul crește liniar cu viteza, rotunjit la întreg.

Valorile se reglează din `FpsController` (secțiunea „Cadere”): `safeFallSpeed` și `fatalFallSpeed`.

## Pe hartă (măsurat în joc)

| Cădere | Damage |
|---|---|
| 4 m (magazia din curte, turnul Outpost, pasarelele) | 0 |
| 5,5 m | 0 |
| 6 m | 6 |
| 8 m | 27 |
| 9,5 m (săritură peste parapetul laboratorului, pe sol) | 42 |
| 12 m | 63 |
| 14 m | 80 |
| 17 m | mort |

De pe acoperișul laboratorului (8,4 m) poți coborî fără damage pe pasarela de nord sau pe podurile spre A (4 m),
sau direct pe sol cu aproximativ 42 de damage.

## Feedback

- Privirea e trasă în jos la aterizare, mai tare la căderi mai mari.
- O cădere cu damage te încetinește la fel ca după o săritură.
- Damage-ul trece prin `Health`, deci apare în HUD și în animația de lovitură ca orice alt damage.
- La respawn viteza se resetează, ca o teleportare să nu dea o „aterizare” falsă.
