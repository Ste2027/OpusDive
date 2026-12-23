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

1. **Resoconto con annulla:** elenco di cosa ha fatto e ritorno indietro dove l'app lo permette.
2. **Modalità insegnante:** indica il prossimo punto e aspetta che lo prema la persona.

Dopo: impara guardando, routine a orario o a evento, contatore d'uso, comandi dal telefono.

## Video continuo

Studio a parte. Entra nel piano solo con misure che lo giustificano.

## Regole per tutti i passi

- Istruzioni, memoria e impostazioni sono file di testo sul PC, fuori da git.
- Claude non può leggerli dallo schermo né scriverli con mouse e tastiera: una pagina web potrebbe convincerlo a cambiarli. Riceve le istruzioni solo dal programma.
- Le istruzioni personali valgono come una richiesta. Non tolgono le conferme per le azioni rischiose.
- Quello che oggi funziona resta uguale finché la persona non cambia un'impostazione.
