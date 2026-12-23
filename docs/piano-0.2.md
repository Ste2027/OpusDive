# Piano 0.2 e 0.3

Deciso il 23 dicembre 2026. Un passo alla volta: ogni passo si costruisce, si prova e resta usabile da solo.

## 0.2: OpusDive ti conosce

| Passo | Cosa cambia per chi lo usa | Dove | Fatto quando |
|---|---|---|---|
| 1. Impostazioni | Ingranaggio sull'isola: istruzioni personali ("usa sempre Brave") e velocità del mouse | `Settings.cs`, `SettingsWindow.cs`, `Agent.cs`, `Engine.cs`, `Gate.cs` | Un'istruzione cambia davvero quello che Claude fa, e Claude non può modificarla |
| 2. Scorciatoia | Si sceglie al posto di Ctrl+Spazio | `Host.cs` | Una scorciatoia nuova funziona per parlare e per scrivere; se è occupata lo dice |
| 3. Memoria | Ricorda le abitudini. Si leggono, si cancellano, si spengono | `Memory.cs`, `Commands.cs` | "Ricorda che…" vale anche dopo un riavvio; "cosa sai di me?" mostra tutto |
| 4. Risposte a voce | Legge la risposta con le voci di Windows. Spente all'inizio | `Speaker.cs` | Si interrompe con Esc o parlando; il microfono aperto non sente sé stesso |
| 5. Dettatura ovunque | Tieni un tasto, parli, il testo pulito compare dove scrivi | `Dictate.cs`, `Host.cs` | Funziona in Blocco note, browser e Discord; mai nei campi password; non preme Invio |
| 6. Correggere senza pausa | Scrivi mentre lui lavora, senza fermarlo | `Host.cs`, `Engine.cs` | Le lettere non finiscono nell'app che Claude sta usando |

Poi test completi, pagina GitHub e versione 0.2.0.

## 0.3: cose che Skydive non ha

Fatti il 23 dicembre 2026: `Journal.cs` (resoconto e annulla) e il comando `guide` in `Engine.cs` (insegnante).

1. **Resoconto con annulla:** elenco di cosa ha fatto e ritorno indietro dove l'app lo permette.
2. **Modalità insegnante:** indica il prossimo punto e aspetta che lo prema la persona.

Dopo: impara guardando, routine a orario o a evento, contatore d'uso, comandi dal telefono.

## Video continuo

Claude non riceve video, solo immagini ferme. La soluzione è dividere il lavoro: il PC guarda sempre, Claude decide.

- **Nei giochi** (`Motion.cs`): 30 sguardi al secondo, le cose che si muovono arrivano a Claude come m1, m2, … Lui scrive `click m1`, il PC prende la mira all'ultimo momento.
- **Nel resto** (`Lookout.cs`): `watch` tiene d'occhio una finestra e sveglia Claude solo quando cambia qualcosa.

Misure del 23 dicembre 2026 (`opusdive.exe motion-test 25`, Sonnet low, immagini disegnate dal programma): 0 colpiti su 25 con la sola immagine, 23 su 25 con `click m…`, prima riga dopo 756 e 737 ms. Giochino nel browser, una partita per versione: 0.1.4 con 0 colpi e 16 mancati, la nuova con 6 colpi e 1 mancato. Dare a Claude anche velocità e posizione prevista peggiora: si mette a fare i conti (1,9 s) e sbaglia lo stesso.

Limiti: non serve quando si muove tutta l'immagine (giochi 3D, telecamera che scorre) e non riconosce le cose, vede solo colore, misura e direzione.

## Regole per tutti i passi

- Istruzioni, memoria e impostazioni sono file di testo sul PC, fuori da git.
- Claude non può leggerli dallo schermo né scriverli con mouse e tastiera: una pagina web potrebbe convincerlo a cambiarli. Riceve le istruzioni solo dal programma.
- Le istruzioni personali valgono come una richiesta. Non tolgono le conferme per le azioni rischiose.
- Quello che oggi funziona resta uguale finché la persona non cambia un'impostazione.
