# Badge NFC

*[English](README.en.md)*

Prépare des badges NFC pour les bornes d'arcade qui lisent les cartes **Aime** (SEGA) : un badge MIFARE Classic
vierge devient une carte Aime avec son propre code d'accès, enregistré sur un serveur Aimedb
(ARTEMiS, ArcServer…). Le joueur garde ensuite ses profils de jeu sur ce badge.

Programme Windows (un seul `.exe`, rien à installer) en dix langues : français, English, Deutsch, Español,
Italiano, Português, Nederlands, Polski, 简体中文, 日本語 (liste « Langue » dans la fenêtre).

## Lecteurs compatibles

Tout lecteur NFC **PC/SC** reconnu par Windows (service « Carte à puce ») : ACR122U, ACR1252U, Sony RC-S380…
L'ACR122U est le plus courant ; les autres lecteurs n'ont pas tous été essayés.

## Badges

- **MIFARE Classic 1K** (vierge, clé d'usine) : peut recevoir un code (secteur 0, comme une carte Aime) et les clés Aime.
- **Carte Aime ou badge déjà écrit par Badge NFC** : peut être réécrit ou remis à l'état vierge.
- **NTAG, FeliCa, Banapass, MIFARE à clés inconnues** : ne peuvent pas être écrits. Les lecteurs des émulateurs
  leur donnent un code tiré de leur identifiant (gravé dans la puce) : Badge NFC peut l'enregistrer sur le serveur.

## Utilisation

1. Pose le badge sur le lecteur, **Lire le badge** : type du badge, code déjà présent et, s'il est connu du
   serveur, son compte et les pseudos du joueur.
2. **Trouver un code libre** : un code de 20 chiffres tiré au hasard (préfixe réglable) que le serveur n'a encore
   donné à aucune carte. Ou tape ton propre code puis **Vérifier ce code**.
3. *(facultatif)* **Nom du joueur** : noté dans le registre des badges.
4. **Écrire le badge** : le code est écrit puis relu ; il est ensuite enregistré sur le serveur (un compte créé),
   sauf si la case est décochée ou si le code a déjà un compte. Un seul compte par badge.
5. **Enregistrer l'identifiant** (badges non inscriptibles seulement) : crée le compte du code de son identifiant.
6. **Réinitialiser le badge** : le secteur 0 redevient vierge (clé d'usine). Le compte reste sur le serveur.
   Rien n'est écrit si les bits d'accès du badge ne le permettent pas ; le bloc 0 et les autres secteurs ne sont
   jamais touchés.

### Registre des badges (badge perdu)

Chaque badge écrit est noté dans `badges.csv` (à côté du programme) : date, code, UID du badge, compte, pseudos,
poste, nom du joueur. Le fichier n'est jamais réécrit, seulement complété ; une copie `badges.csv.bak` est faite à
chaque démarrage.

**Badges enregistrés…** affiche ce registre sans serveur (tri, recherche par nom, pseudo, code, UID ou date).
**Refaire un badge avec ce code** remet le code dans la fenêtre : pose un badge vierge, **Écrire le badge**, et le
joueur retrouve son compte (aucun nouveau compte n'est créé). **Exporter…** enregistre une copie du registre.

## Réglages (`BadgeNfc.ini`, créé à côté du programme)

| Clé           | Rôle                                                                                   | Par défaut          |
|---------------|----------------------------------------------------------------------------------------|---------------------|
| `SERVEUR`     | adresse du serveur Aimedb                                                              | `127.0.0.1`         |
| `PORT`        | port Aimedb                                                                            | `22345`             |
| `WEB`         | port de la page `/badge/<code>` du serveur (pseudos du compte) ; sans elle, seul le numéro du compte s'affiche | `8088` |
| `CLE`         | clé AES de l'Aimedb                                                                    | `Copyright(C)SEGA`  |
| `PREFIXE`     | début des codes tirés au hasard                                                        | `5`                 |
| `LECTEUR`     | nom (ou partie du nom) du lecteur à choisir                                            | le premier          |
| `ENREGISTRER` | `1` : enregistrer le code écrit sur le serveur ; `0` : écrire le badge seulement       | `1`                 |
| `LANGUE`      | `fr` `en` `de` `es` `it` `pt` `nl` `pl` `zh` `ja`                                      | langue de Windows (sinon anglais) |
| `REGISTRE`    | dossier (ou fichier `.csv`) du registre des badges, par ex. un partage réseau commun à plusieurs postes ; s'il est injoignable, le registre local est utilisé | à côté du programme |

Tout se fait aussi dans la fenêtre ; les réglages sont enregistrés à la fermeture. Le journal de chaque opération
est gardé dans `BadgeNfc.log`.

## À savoir

- Les codes commençant par **3** ou **010** sont pris pour des Banapass / cartes à puce par certains serveurs :
  évite ces préfixes.
- Écrire les clés d'un secteur MIFARE est définitif si les bits d'accès sont faux : Badge NFC n'écrit que des
  valeurs vérifiées (configuration de transport `FF 07 80 69`), mais teste d'abord sur un badge sans importance.
- L'enregistrement d'un compte demande que le serveur accepte les nouvelles cartes (`allow_user_registration`) ;
  sinon la borne créera le compte au premier passage du badge.

## Compiler

.NET 8 SDK, Windows :

```
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

## Licence

GPL v3 (voir `LICENSE`).
