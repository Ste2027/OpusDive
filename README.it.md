# OpusDive

[English](README.md) · **Italiano**

Claude controlla il tuo PC Windows: parli o scrivi, lui usa mouse e tastiera. Sa anche giocare. C# / .NET 10, voce locale.

> Progetto non ufficiale. Non è affiliato ad Anthropic né a OpenAI, e nessuna delle due lo approva. Claude e Opus sono nomi di Anthropic.

**Stato:** versione iniziale, provata su un solo PC (Windows 11). L'isola è solo in italiano.

## Installazione

Servono Windows 10 2004 o successivo, [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) e [Claude Code](https://code.claude.com/docs) con l'accesso fatto (`claude auth login`).

```powershell
dotnet build src/opusdive.csproj -c Release -o build
```

Per la voce scarica il modello (574 MB):

```powershell
mkdir models
curl.exe -L -o models\ggml-large-v3-turbo-q5_0.bin https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-large-v3-turbo-q5_0.bin
```

`build\opusdive.exe doctor` controlla che ci sia tutto. Le richieste consumano i limiti del tuo piano Claude.

## Uso

| Modo | Comando | Cervello |
|---|---|---|
| Dentro Claude (MCP) | `claude mcp add --scope user opusdive -- "<percorso>\build\opusdive.exe" mcp` | la sessione Claude aperta |
| Isola in alto, `Ctrl+Spazio` | `build\opusdive.exe` | Claude Code CLI con il tuo piano (`claude auth login`) |
| Una richiesta | `build\opusdive.exe run "apri il blocco note e scrivi ciao"` | come sopra |

Con `run`, metti ogni richiesta tra virgolette: più richieste vanno in sequenza e condividono la memoria.

Avvio con Windows: `opusdive.exe autostart on`, `off` per toglierlo, `status` per vederlo.

Altri comandi: `doctor`, `mic`, `look`, `act "riga" ...`, `bench`, `test`.

## Voce e modelli

- Tieni premuto `Ctrl+Spazio`, parla, rilascia. Un tocco breve apre il campo di testo. L'isola mostra i passi, poi il risultato, e sparisce da sola. L'audio resta sul PC, a Claude arriva il testo.
- Mentre Claude lavora, tieni premuto `Ctrl+Spazio` e correggilo ("no, l'altra finestra"). Si mette in pausa, poi riprende da dove è con la correzione. Con un tocco breve la scrivi. "Fermati" o "basta" chiudono il compito.
- Il modello vocale sta in `models/ggml-large-v3-turbo-q5_0.bin` (Hugging Face, `ggerganov/whisper.cpp`).
- Modello scelto dalla richiesta: Haiku (low) per azioni semplici, Sonnet (medium) per testi, giochi e compiti lunghi, Opus (high) per codice e progetti. Se il modello si blocca, passa al successivo.
- Per scegliere a mano: inizia con `/haiku`, `/sonnet` o `/opus`.

## Memoria e appunti

- Claude ricorda le ultime 6 richieste per 30 minuti ("ora chiudilo"). Restano solo in memoria.
- Quello che impara su giochi e app va in `notes\<argomento>.txt`. Puoi leggere, correggere o cancellare i file.

## Giochi

- Se Claude non conosce il gioco, prima cerca guide e legge le trascrizioni dei video, poi gioca.
- Comandi `hold w 800` (tasto tenuto premuto), `hold lmb 1500` (tasto del mouse) e `turn 300 -50` (visuale): i due per il mouse valgono solo nei giochi. Fino a 400 turni per partita, `Esc` ferma.
- Coda: mentre una mossa lunga è in corso, Claude guarda lo schermo e scrive già la prossima. L'isola mostra quante mosse sono in coda. Se una mossa fallisce, la coda si svuota.
- Adatto a giochi a turni o lenti. Ogni decisione richiede circa 3 secondi: i giochi di riflessi restano troppo veloci.

## Perché è veloce

- La finestra arriva a Claude come testo (UI Automation), non come immagine. Dopo la prima lettura arrivano solo le differenze.
- Più passi in una sola risposta. Ogni riga parte mentre Claude scrive la successiva.
- Attesa della reazione dello schermo al posto di pause fisse.
- Il processo Claude è già avviato quando arriva la richiesta.
- Comandi semplici (scorri, apri app, nuova scheda, volume) senza modello.

## Sicurezza

- `Esc` ferma tutto. Muovere il mouse durante un'azione la interrompe.
- Chiede "Consenti" solo per: pagamenti, eliminazioni e disinstallazioni, messaggi e pubblicazioni, permessi ad app, comandi in un terminale. Vale solo un clic vero del mouse.
- Campi password rifiutati. L'app Claude non è controllabile, quindi non può approvare i propri permessi.
- Registro in `build\logs` (del testo digitato resta solo la lunghezza).
- Le regole guardano nomi e tasti: riducono il rischio, non lo azzerano.
- Il testo delle finestre lette viene inviato a Claude; gli screenshot solo quando servono.

## Sviluppo

```
dotnet build src/opusdive.csproj -c Release -o build
build\opusdive.exe test
build\opusdive.exe test <voce.wav>    (isola, voce e correzione; WAV 16 kHz)
build\opusdive.exe gui <cartella>
node tests\mcp-smoke.mjs build\opusdive.exe
```

## Crediti e licenza

Codice scritto da zero, licenza [MIT](LICENSE). Idee studiate in [Freefall](https://github.com/walidboulanouar/freefall), [Open Skydive](https://github.com/Anil-matcha/open-skydive), [Opensky](https://github.com/saadkamal/opensky) e [DeskDive](https://github.com/lymvista/DeskDive). Voce: [Whisper.net](https://github.com/sandrohanea/whisper.net) e [whisper.cpp](https://github.com/ggml-org/whisper.cpp).
