<img src="docs/cover.png" alt="OpusDive. Claude guida il tuo PC Windows. Tu parla e basta." width="100%">

# OpusDive

[English](README.md) · **Italiano**

Claude controlla il tuo PC Windows: parli o scrivi, lui usa mouse e tastiera. Sa anche giocare. C# / .NET 10, voce locale.

[<img src="docs/demo.gif" alt="Claude calcola il 18% di 249 con la calcolatrice, disegna una casa con il sole in Paint e gioca al dinosauro" width="100%">](docs/demo.mp4)

Velocità reale, niente è accelerato ([il video](docs/demo.mp4), 54 s). Le due richieste le ha scritte uno script per la ripresa; il resto è Claude.

> Progetto non ufficiale. Non è affiliato ad Anthropic né a OpenAI, e nessuna delle due lo approva. Claude e Opus sono nomi di Anthropic.

<img src="docs/island.png" alt="L'isola: campo di testo, lavoro in corso, richiesta di permesso, risultato" width="560">

[<img src="docs/dinosaur.gif" alt="Claude gioca al dinosauro di Chrome e arriva a 1.232 punti" width="100%">](docs/dinosaur.mp4)

La richiesta era solo "apri il dinosauro di Chrome, mettilo a schermo intero e gioca per due minuti". Velocità reale, ingrandito da una registrazione a schermo intero, con il punteggio spostato più vicino. È la fine della migliore di cinque partite; [il video](docs/dinosaur.mp4) le mostra tutte (da 293 a 1.232 punti).

**Stato:** versione iniziale, provata su un solo PC (Windows 11). L'isola è in italiano su Windows italiano, altrimenti in inglese (`OPUSDIVE_LANG=it` o `en` per scegliere).

## Installazione

Servono Windows 10 2004 o successivo (x64) e [Claude Code](https://code.claude.com/docs) con l'accesso fatto (`claude auth login`).

1. Scarica lo zip dall'[ultima versione](https://github.com/Ste2027/OpusDive/releases/latest) ed estrailo.
2. Avvia `opusdivew.exe`. Il programma non è firmato, quindi SmartScreen può avvisare: "Ulteriori informazioni", poi "Esegui comunque".

Oppure compilalo con [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0). I comandi più sotto usano `build\`, dove finisce il programma:

```powershell
git clone https://github.com/Ste2027/OpusDive
cd OpusDive
dotnet build src/opusdive.csproj -c Release -o build
```

`release.ps1` crea lo zip della versione, che funziona senza .NET.

Per la voce tieni premuto `Ctrl+Spazio`: la prima volta chiede di scaricare il modello (574 MB, controllato con uno SHA-256 fisso). `opusdive.exe voice` fa lo stesso dal terminale. Serve anche [Microsoft Visual C++ Redistributable x64](https://aka.ms/vs/17/release/vc_redist.x64.exe), quasi sempre già presente.

`build\opusdive.exe doctor` controlla che ci sia tutto. Le richieste consumano i limiti del tuo piano Claude.

## Uso

| Modo | Comando | Cervello |
|---|---|---|
| Dentro Claude (MCP) | `claude mcp add --scope user opusdive -- "<percorso>\build\opusdive.exe" mcp` | la sessione Claude aperta |
| Isola in alto, `Ctrl+Spazio` | `build\opusdive.exe` | Claude Code CLI con il tuo piano (`claude auth login`) |
| Una richiesta | `build\opusdive.exe run "apri il blocco note e scrivi ciao"` | come sopra |

Con `run`, metti ogni richiesta tra virgolette: più richieste vanno in sequenza e condividono la memoria.

Avvio con Windows: `opusdive.exe autostart on`, `off` per toglierlo, `status` per vederlo.

Altri comandi: `voice`, `block`, `unblock`, `doctor`, `mic`, `look`, `act "riga" ...`, `bench`, `test`.

## Voce e modelli

- Tieni premuto `Ctrl+Spazio`, parla, rilascia. Un tocco breve apre il campo di testo. L'isola mostra i passi, poi il risultato, e sparisce da sola. L'audio resta sul PC, a Claude arriva il testo.
- **Dettatura ovunque:** tieni premuto `Ctrl+Maiusc+Spazio` e parla. Il testo compare dove hai il cursore, in qualsiasi app. Prima Claude sistema punteggiatura ed errori: richiede circa un secondo e si può spegnere. Non preme mai Invio e non scrive nei campi password.
- L'isola resta sopra a tutte le app, anche a schermo intero. La coprono solo i giochi nel vecchio schermo intero esclusivo: lì scegli "senza bordi".
- Con più schermi sta su quello principale di Windows. Nelle impostazioni puoi farle seguire la finestra attiva.
- **Ingranaggio sull'isola:** apre le impostazioni. Istruzioni personali ("usa sempre Brave"), memoria, le due scorciatoie, velocità del mouse, risposte lette ad alta voce con una voce di Windows.
- **"Cosa hai fatto?"** elenca i passi dell'ultimo compito. **"Annulla quello che hai fatto"**, o la freccia sull'isola, rimette com'era: il PC ripristina campi, caselle e cursori e chiude le finestre aperte dal compito; Claude prova il resto dentro l'app. Quello che hai cambiato tu nel frattempo resta. Ciò che è stato inviato, comprato o eliminato per sempre non torna.
- **"Insegnami a..."** o "guidami passo passo": segna sullo schermo la prossima cosa, aspetta che tu la faccia e ti riporta sulla strada dopo un clic sbagliato. Non clicca al posto tuo, a meno che tu dica "fallo tu".
- **Testo selezionato:** seleziona qualcosa in un'app qualsiasi, poi chiedi "spiega", "traduci" o "correggi". A Claude arriva il testo selezionato. I tuoi appunti di Windows restano com'erano.
- **Musica e volume delle singole app:** "Spotify al 30", "alza un po' Discord", "muto il browser", "che canzone è?". Senza modello: meno di 0,2 s nelle nostre prove.
- **"Dov'è il PDF di storia della settimana scorsa?":** trova i tuoi file per nome, contenuto, tipo e data con l'indice di Windows, e mostra i cinque migliori. "Apri il primo" lo evidenzia nella sua cartella; niente si apre da solo. Su 30 file presi a caso, chiesti con due parole del nome e il tipo, quello giusto era nei primi cinque 26 volte.
- **"Continua"** riprende un compito interrotto da `Esc`, dal limite del piano o da un blocco, fino a tre giorni dopo. Guarda a che punto era e non deve inviare, comprare o eliminare due volte.
- "Avvisami quando finisce lo scaricamento": tiene d'occhio quella finestra e non consuma il tuo piano finché non cambia qualcosa.
- **Per nome:** di' "chiamati Jarvis" (o scegli Jarvis, Opus o Claude nelle impostazioni), poi "Jarvis, apri Spotify" senza premere niente. "Disattiva il nome" lo spegne. All'inizio è spento, perché tiene acceso il microfono: di ogni frase viene trascritto solo l'inizio, su questo PC, e senza il nome viene buttato e non arriva a Claude.
- **Lavori in sottofondo:** "Cercami il miglior mouse sotto i 50 euro mentre gioco", "guarda in sottofondo quali dei miei PDF parlano di storia". Non toccano mouse, tastiera e finestre; il risultato arriva sull'isola quando hai finito. "A che punto è la ricerca?" e "ferma la ricerca".
- **Diario:** "Dove eravamo rimasti con HOI4?", "cosa abbiamo fatto ieri?", "segna nel diario di HOI4: manca la bandiera". Risponde il PC, senza Claude. Sa solo quello che hai chiesto a OpusDive. "Cancella il diario di HOI4" toglie quelle voci.
- **Telefono (nuovo):** "Collega il telefono" mostra un codice QR. L'app avvia giochi Steam e routine, comanda la musica, accetta richieste e manda notifiche per promemoria e compiti finiti. Serve [Tailscale](https://tailscale.com/download), gratuito, su entrambi. I passi rischiosi si confermano solo al PC. "Scollega il telefono" chiude tutto.
- **Parla per primo**, al massimo tre volte al giorno e mai sopra un gioco a schermo intero: errori o poco spazio sul disco, batteria, un lavoro interrotto, una cosa che gli chiedi ogni sera alla stessa ora. "C'è qualcosa che devo sapere?" lo chiede subito, "non avvisarmi più del disco" toglie un argomento, "smettila di avvisarmi da solo" spegne tutto.
- **Ascolto continuo:** `Ctrl+Alt+V` (o il pulsante con le cuffie sull'isola) lascia acceso il microfono. Parla e basta, con una pausa dopo ogni richiesta. Resta in vista il segno "In ascolto". Lo spengono gli stessi tasti, la sua X, "basta" quando non sta lavorando, o dieci minuti senza richieste.
- In entrambi i modi comincia mentre stai ancora parlando: con "Apri la calcolatrice e poi..." la calcolatrice si apre prima che tu finisca. I passi rischiosi aspettano la fine della frase.
- Con l'ascolto continuo sente anche altre persone e i video. Claude ignora ciò che non è per lui, ma ogni frase consuma un po' del tuo piano e il suo testo arriva a Claude. Se altri parlano, meglio `Ctrl+Spazio`.
- "Mostrami dove..." disegna sullo schermo: cerchi, riquadri, frecce, etichette. `Esc`, lo scorrimento o lo spostamento della finestra li tolgono.
- Mentre Claude lavora, tieni premuto `Ctrl+Spazio` e correggilo ("no, l'altra finestra"). Si mette in pausa, poi riprende da dove è con la correzione. Con un tocco breve la scrivi. Se nelle impostazioni attivi "Claude continua a lavorare mentre scrivo una correzione", non si ferma nemmeno. "Fermati" o "basta" chiudono il compito.
- Il modello vocale sta in `models/ggml-large-v3-turbo-q5_0.bin` (Hugging Face, `ggerganov/whisper.cpp`).
- Modello scelto dalla richiesta: Sonnet (medium) per quasi tutto, con meno ragionamento nei giochi, Opus (high) per codice e progetti. Se il modello si blocca, passa al successivo.
- Disegni in Paint e simili: curve e ovali con il pennello, riempimenti, ombre, e un controllo del risultato prima di finire. Per i disegni 3D o realistici usa Opus (una ciambella in Paint: 44 secondi).
- Per scegliere a mano: inizia con `/haiku`, `/sonnet` o `/opus`.

## Memoria e appunti

- Claude ricorda le ultime 6 richieste per 30 minuti ("ora chiudilo"). Restano solo in memoria.
- "Ricorda che la playlist per lavorare è Studio", "cosa sai di me?" e "dimentica che..." gestiscono quello che sa di te. Tiene anche le abitudini che dici di passaggio; una casella nelle impostazioni lo spegne.
- Quello che impara su giochi e app va in `notes\<argomento>.txt`. Puoi leggere, correggere o cancellare i file.

## Routine

- "Salva questo come *lavoro*" conserva l'ultima richiesta riuscita. "Fai *lavoro*" la ripete. I passi semplici li rifà il PC da solo, senza Claude (cinque routine in cinque app di Windows, dieci volte ciascuna con la finestra altrove: giuste 50 volte su 50, da 0,7 a 2,8 s). Alla prima differenza continua Claude.
- "Quali routine ho?" le elenca, "elimina la routine *lavoro*" la toglie. Sono file di testo in `routines`.
- **"Guarda come faccio":** fai una cosa una volta a mano, poi di' "fatto". Elenca i passi che ha visto. "Salva come *fattura*, cambia il cliente" li conserva, "fai *fattura* per Rossi" li ripete con il nome nuovo. Mentre guarda resta un punto rosso sull'isola; lo fermano `Esc` o dieci minuti.
- **A orario:** "Riordina i download ogni venerdì alle 18". "Quali orari ho?" e "togli l'orario di ..." li gestiscono.
- **Quando succede qualcosa:** "Quando arriva un PDF in Download, spostalo in Studio". Riconosce file nuovi in una cartella, un'app aperta e l'accesso a Windows. "Quali eventi ho?" li elenca. Un programma arrivato così non viene mai aperto da solo.
- Entrambi funzionano a isola accesa. Aspettano che tu abbia lasciato il PC, avvisano per dieci secondi (`Esc` salta), chiedono come sempre prima dei passi rischiosi e non partono a PC bloccato o sopra il 90% del limite di 5 ore. Per un orario saltato chiede prima a te.
- "Quanto ho consumato?" mostra quanto hai usato del piano Claude, nelle 5 ore e nella settimana. All'80% avvisa da solo.

## Giochi

- Se Claude non conosce il gioco, prima cerca guide e legge le trascrizioni dei video, poi gioca.
- Comandi `hold w 800` (tasto tenuto premuto), `hold lmb 1500` (tasto del mouse) e `turn 300 -50` (visuale): i due per il mouse valgono solo nei giochi. Fino a 400 turni per partita, `Esc` ferma.
- Coda: mentre una mossa lunga è in corso, Claude guarda lo schermo e scrive già la prossima. L'isola mostra quante mosse sono in coda. Se una mossa fallisce, la coda si svuota. Una mossa che non cambia nulla sullo schermo viene lasciata dopo 0,9 s.
- Minecraft Java (nuovo, ancora in prova): il PC legge i tuoi tasti e la sensibilità del mouse, gira la visuale in gradi, fabbrica con il libro delle ricette, si ferma se perdi cuori e mette in pausa il tuo mondo mentre Claude pensa. Usa solo schermo, file delle impostazioni e tasti. Prime partite in un mondo: banco da lavoro dopo 123 s invece di 355, prima pietra dopo 336 s invece di 451. Piccone di pietra entro otto minuti: non ancora raggiunto.
- Snake: Claude trova il campo, poi guida il PC da solo, senza aspettare il modello.
- Riflessi: Claude scrive le regole (`when ZONA left 90 jump space`), poi `react 240 again space` le fa eseguire al PC, partita dopo partita, cercando da solo il tempo giusto. Dinosauro di Chrome su uno schermo a 280 Hz: 1.232 punti nel video, 2.122 con regole scritte da noi a mano. Nei giochi di prova: 10 ms tra la luce e il tasto, 60 note su 60 con errore medio di 1,5 ms, bersagli cliccati in 20 ms.
- Cose che si muovono: nei giochi il PC guarda lo schermo 30 volte al secondo e dice a Claude che cosa si muove. Claude sceglie quale, il PC prende la mira. Su 25 immagini di prova con bersagli mobili: nessuno colpito con la sola immagine, 23 così, alla stessa velocità (0,7 s). In un giochino nel browser con palle che rimbalzano, una partita per versione: prima 0 colpi e 16 mancati, ora 6 colpi e 1 mancato.
- Sguardi brevi: dove le cose impiegano un secondo o più ad arrivare, Claude guida da solo, circa uno sguardo al secondo, e sa tra quanto ogni cosa raggiunge il bordo, anche con lo sfondo che scorre. Due giochini di prova da un minuto, 0.3.1 contro ora: colpi per partita 7,3 prima, 0,3 ora (3 partite ciascuna); palline prese 7 su 18 prima, 16,5 ora (2 partite ciascuna). Servono circa il triplo delle risposte.
- Claude non vede video: riceve immagini ferme e, nei giochi, l'elenco di ciò che si muove. L'elenco segue uno sfondo che scorre, ma resta vuoto quando gira la visuale, come nei giochi 3D.
- Ogni decisione di Claude richiede circa 2,5 secondi: restano fuori i giochi in cui ogni istante chiede un giudizio nuovo.

## Perché è veloce

- La finestra arriva a Claude come testo (UI Automation), non come immagine. Dopo la prima lettura arrivano solo le differenze.
- Più passi in una sola risposta. Ogni riga parte mentre Claude scrive la successiva.
- Attesa della reazione dello schermo al posto di pause fisse.
- Il processo Claude è già avviato quando arriva la richiesta.
- Comandi semplici (scorri, apri app, nuova scheda, volume) senza modello.

## Confronto

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/benchmark-dark.svg">
  <img src="docs/benchmark-light.svg" alt="Secondi per compito, mediana. Modulo web: OpusDive 5,2, Claude Code con OpusDive 9,1, Claude Code con localdive 17,9, Open Skydive 27,1. Tabella: OpusDive 4,0, Claude Code con OpusDive 5,5, Claude Code con localdive 13,7, Open Skydive 68,9. Calcolatrice: OpusDive 7,1, Claude Code con OpusDive 11,9, Claude Code con localdive 39,8, Open Skydive 40,5. Ordine nel negozio: OpusDive 11,0, Claude Code con OpusDive 16,5, Claude Code con localdive 46,8, Open Skydive 89,6. Figure: OpusDive 6,8, Claude Code con OpusDive 7,7, Claude Code con localdive non misurato, Open Skydive 20,3." width="880">
</picture>

Cinque compiti, tre giri, stesso PC, stesso piano Claude e stesso modello (Sonnet 5.5) per tutti. Le barre mostrano la mediana delle prove con risultato giusto. Risultati sbagliati: OpusDive 0 su 15, Claude Code con OpusDive 0 su 15, Claude Code con [localdive](https://github.com/EschatiaLabs/localdive) 1 su 12, [Open Skydive](https://github.com/Anil-matcha/open-skydive) 2 su 15.

Da leggere con cautela: il test l'ha fatto ed eseguito l'autore di OpusDive, che prima aveva usato gli stessi cinque compiti per correggere OpusDive. localdive è stato usato senza le parti che richiedono un modello locale, e non sulle figure. Skydive di OpenAI non è stato misurato (in Italia non c'è sui piani personali), e nemmeno i progetti che non funzionano con un piano Claude. Prove e regole sono in [docs/benchmark.json](docs/benchmark.json). Per provare qualsiasi agente sugli stessi compiti: `python bench/server.py`. La tabella delle funzioni è nel [README inglese](README.md#compared-with-others).

## Sicurezza

- `Esc` ferma tutto.
- Prendi pure il mouse quando ti serve: Claude lo lascia subito, aspetta che mouse e tastiera siano fermi da 2,5 secondi, riguarda lo schermo e continua. Dopo due minuti rinuncia. Dentro Claude (MCP) prendere il mouse ferma tutto.
- Chiede "Consenti" solo per: pagamenti, eliminazioni e disinstallazioni, messaggi e pubblicazioni, permessi ad app, comandi in un terminale o nella finestra Esegui, e programmi avviati da una cartella o da un download (quelli installati no). Vale solo un clic vero del mouse.
- La domanda prima di un invio mostra finestra, campo e testo che parte. Se qualcosa cambia prima del tuo sì, non parte nulla. Se il testo non si può leggere, lo dice.
- Dice "fatto" solo dopo aver riguardato, quando il PC non ha potuto confermare che un testo o un clic è arrivato.
- App vietate (gestori di password e home banking già in elenco, più le tue con `opusdive.exe block "La mia banca"`): non vengono lette, sono nere negli screenshot e non si possono aprire né usare. Il controllo guarda nome del programma e titolo della finestra: un sito che non si nomina nel titolo può sfuggire.
- Campi password rifiutati. L'app Claude non è controllabile, quindi non può approvare i propri permessi.
- Registro in `build\logs` (del testo digitato resta solo la lunghezza). `logs\unfinished.txt` tiene i passi di un compito interrotto per "continua", senza il testo digitato. `logs\slow.txt` annota le risposte molto lente, solo i tempi.
- Le regole guardano nomi e tasti: riducono il rischio, non lo azzerano.
- Il testo delle finestre lette viene inviato a Claude; gli screenshot solo quando servono. Gli arrivano anche le tue istruzioni, quello che ricorda di te e il testo dettato, se non spegni la correzione.
- "Guarda come faccio" conserva pulsanti, scorciatoie, titoli delle finestre e il testo che resta in un campo quando lo lasci. Niente singoli tasti, niente immagini, niente da campi password o app vietate, né password rese visibili, numeri di carta o codici, per quanto li tradisce il nome del campo o il numero. I passi restano sul PC in `routines`; arrivano a Claude quando li ripeti.
- Un lavoro in sottofondo ha o la ricerca sul web o i tuoi file, mai entrambi, e nessun altro strumento. Sul web va solo la tua richiesta. Per una domanda sui file arrivano a Claude nomi, date e l'inizio del testo di 40 file al massimo.
- Il diario sta in `opusdive-diary-AAAA-MM.txt`, un file di testo al mese che resta sul PC: richiesta, finestra e risultato. Righe con password, codici o app vietate non vengono scritte. Si spegne nelle impostazioni.
- L'app per il telefono è spenta finché non ne colleghi uno. Il suo server si raggiunge solo da questo PC; Tailscale lo porta ai tuoi dispositivi, cifrato. Ogni richiesta è firmata con una chiave che non lascia il telefono. Le notifiche passano dal servizio di Google o Apple, cifrate: le legge solo il telefono. Con l'HTTPS di Tailscale il nome del PC finisce in un registro pubblico di certificati.
- Per l'annulla ricorda che cosa c'era nei campi che ha cambiato: solo in memoria e solo per l'ultimo compito. I campi password non vengono mai letti.
- Istruzioni, memoria e impostazioni sono file di testo sul PC. Claude non può aprirli né cambiarli con mouse e tastiera: una pagina web non può convincerlo a farlo.

## Sviluppo

```
dotnet build src/opusdive.csproj -c Release -o build
build\opusdive.exe test
build\opusdive.exe test <voce.wav>    (isola, voce e correzione; WAV 16 kHz)
build\opusdive.exe gui <cartella>
node tests\mcp-smoke.mjs build\opusdive.exe
```

## Prossimi passi

- richieste dal telefono, quando si potrà fare in modo sicuro

Per i giochi: [piano dei riflessi](docs/piano-riflessi.md). In `src/Dash.cs` c'è un giocatore di Geometry Dash che impara a tentativi, non finito: Claude non lo usa ancora.

## Crediti e licenza

Codice scritto da zero, licenza [MIT](LICENSE). Idee studiate in [Freefall](https://github.com/walidboulanouar/freefall), [Open Skydive](https://github.com/Anil-matcha/open-skydive), [Opensky](https://github.com/saadkamal/opensky) e [DeskDive](https://github.com/lymvista/DeskDive). Voce: [Whisper.net](https://github.com/sandrohanea/whisper.net) e [whisper.cpp](https://github.com/ggml-org/whisper.cpp).
