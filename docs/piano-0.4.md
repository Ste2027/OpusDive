# Piano 0.4: OpusDive lavora anche quando non glielo chiedi

Scritto il 23 dicembre 2026, approvato la stessa sera. Stesse regole del [piano 0.2](piano-0.2.md): un passo alla volta, ognuno provato e usabile da solo.

Decisione: i modelli restano i 5.5. Dalla 0.3.1 Sonnet fa anche le richieste semplici, perché nelle prove Haiku faceva più passaggi e a volte sbagliava.

## Stato al 24 dicembre 2026

I passi 1-6 sono fatti, nel ramo `0.4-lavori`. Le regole dei giochi si imparano con "guarda come gioco" (0.4.1, qui sotto).

| Passo | Misura |
|---|---|
| 1. Quasi video | Quale di tre blocchi arriva ultimo: 0 su 25 con la sola immagine, 25 su 25 con la striscia (4,8 s) e 25 su 25 con le parole del PC (0,85 s). Perciò parole, e striscia solo quando il PC non riesce a seguire. Giochi di prova: colpi da 7,3 a 0,3, palline da 7 a 16,5 su 18. Occhi a turno: nella simulazione al massimo 8 punti in più al doppio del consumo, non costruiti |
| 2. Solidità | 10.000 lettere nel Blocco note, 10.000 nel browser e 20.000 in WPF: 0 errori. La 0.3.1 sbagliava 20 testi su 20 nel nuovo Blocco note. Annulla provato in Esplora file, Blocco note, Brave e Word. 102 compiti di fila giusti |
| 3. Contatore | Numeri uguali a quelli dell'app Claude |
| 4. Orari | Partito da solo all'ora giusta. Corretto un blocco: il campo di testo vuoto lasciato aperto lo fermava |
| 5. Eventi | Partito una volta per file. Un nome di file che dava ordini non è stato obbedito |
| 6. Impara guardando | Modulo web di 9 passi mostrato una volta: 5 ripetizioni su 5 con altri nomi e la finestra spostata, 2,8-5,6 s. Cartella più appunto in tre programmi: 2 su 2. La persona era simulata |

## 0.4.1: impara da solo

Chiesto dall'utente il 24 dicembre 2026: "guardati un video su YouTube e impara guardando", senza dover spiegare niente.

| Funzione | Come | Prova |
|---|---|---|
| Video (`study`, `Video.cs`) | Mette in pausa, clicca lungo la barra del tempo, prende nove momenti e legge la trascrizione. Tratti fino a 45 s: quattro immagini grandi. Aspetta la fine delle pubblicità | Video di 8:35 visto in 9,7 s. Tabella pivot imparata e fatta in Excel in 107 s, pubblicità comprese. Aeroplano di carta spiegato, dicendo quali passaggi non erano chiari. 2048: strategia imparata e casella 128 raggiunta in 147 s |
| "Guarda come gioco" (`Spectator.cs`) | Confronta che cosa c'era sullo schermo 0,15 s prima di ogni tasto | Gioco inventato, 40 s di partita: tasti e regole giusti al primo colpo. Poi ha giocato da solo una partita diversa: 26 punti su 29 (10 e 2 prima delle correzioni). Il giocatore era simulato |
| Una volta, più tardi (`Later.cs`) | Promemoria, timer, "tra un'ora", "alle 23 spegni il pc". Solo con le parole dell'utente | 27 frasi, tra cui 10 che non devono far partire niente |
| Conto alla rovescia | `countdown N` prima dell'azione; lungo: piccolo in un angolo, grande negli ultimi 10 s | Ordine giusto 3 volte su 3 con Claude vero |

Corretto strada facendo: in Office italiano `ctrl+s` sottolinea e non salva; ora preme il pulsante Salva. Claude diceva "dopo il video" senza averlo guardato: ora il programma non accetta la fine del compito senza `study`.

Limiti: senza trascrizione restano solo le immagini. Il video si vede a momenti, quindi i gesti veloci possono sfuggire.

## I passi

| Passo | Cosa cambia per chi lo usa | Dove | Fatto quando | Misura |
|---|---|---|---|---|
| 1. Quasi video | Nei giochi e nelle cose che si muovono decide più spesso e vede il movimento, non una foto. Vale per qualsiasi programma | `Agent.cs`, `Motion.cs` | Vedi "Quasi video" qui sotto: ogni parte resta solo se le misure la premiano | medio |
| 2. Solidità | Non scambia più le lettere (circa una ogni 200; le ultime lettere perse nei siti sono già sistemate nella 0.3.1). Annulla provato in programmi veri | `Native.cs`, `Journal.cs` | 10.000 lettere scritte senza errori; annulla provato in Esplora file, Blocco note, un editor di testi e Brave | piccolo |
| 3. Contatore dei consumi | "Quanto ho consumato?" mostra la percentuale del piano nelle 5 ore e nella settimana, e i compiti più costosi. Avviso all'80% | `Brain.cs`, `Usage.cs` | I numeri coincidono con quelli di Claude Code | piccolo |
| 4. Routine a orario | "Fai *lavoro* ogni mattina alle 9". "Quali orari ho?", "togli l'orario di *lavoro*" | `Schedule.cs`, `Routines.cs` | Parte all'ora giusta, anche dopo un riavvio, e rispetta le regole qui sotto | medio |
| 5. Routine a evento | "Quando arriva un PDF in Download, spostalo in Studio". Eventi: file nuovo in una cartella, app aperta, accesso a Windows | `Events.cs` | Parte una volta sola per evento e non reagisce a ciò che fa lei stessa | medio |
| 6. Impara guardando | "Guarda come faccio": fai la cosa una volta, dici "fatto", e diventa una routine. Nei giochi ne ricava regole "quando succede questo, premi quello" | `Observe.cs`, `Journal.cs` | Una procedura di 8 passi mostrata una volta riesce 5 volte su 5, anche con la finestra spostata | grande |

Poi test completi, pagina GitHub e versione 0.4.0. L'ordine non è casuale: il 2 regge quelli dopo, il 3 serve prima di far partire cose da sole, il 6 produce routine che il 4 e il 5 possono avviare.

## Quasi video

Claude lavora a turni e non riceve video. Si può solo accorciare la distanza. Il limite è il consumo: tenere più Claude al lavoro insieme lo moltiplica. Per questo si comincia da ciò che costa meno.

| Parte | Come | Consumo atteso | Resta se |
|---|---|---|---|
| a. Striscia | Una sola immagine con gli ultimi 4-6 momenti, piccoli | Circa come oggi | Colpisce o evita di più, con la stessa attesa |
| b. Regole dal PC | Claude scrive la regola (`when`, `react`, `click m1`), il PC la esegue | Meno di oggi | Già in uso, da allargare |
| c. Occhi a turno | Due Claude sfalsati, al massimo tre, solo nei momenti veloci. Il PC decide quando servono, da quanto cambia lo schermo | Da due a tre volte, solo in quei momenti | Il punteggio sale più del consumo |

- Ogni prova misura insieme punteggio e token, così il confronto è onesto.
- La parte c si accende da sola solo sotto il 50% delle 5 ore, e si può spegnere.
- Limite che resta: ogni decisione nasce su un'immagine vecchia di circa 0,75 s. Il PC copre il ritardo, non lo toglie.

## Regole quando parte da sola

1. **Avvisa prima.** L'isola mostra "Tra 10 secondi: *lavoro*". Esc la salta.
2. **Non ruba il PC.** Se mouse o tastiera sono in uso aspetta una pausa, al massimo 30 minuti. Poi lascia un avviso.
3. **PC bloccato o spento:** non parte. Al ritorno chiede se farla adesso.
4. **Passi rischiosi** (inviare, pagare, eliminare, terminale): chiede come sempre. Senza risposta entro un minuto vale no, e il resoconto lo dice.
5. **Consumi:** non parte se il piano ha superato una soglia, all'inizio 90% delle 5 ore.
6. **Resoconto:** ogni partenza lascia l'elenco dei passi e l'annulla della 0.3.
7. **Solo l'utente** crea orari ed eventi, con le sue parole. Il testo di una pagina o il nome di un file non può farlo, e per Claude resta un dato, mai un ordine.
8. **Programmi arrivati da fuori** (`.exe`, `.msi`, script, collegamenti) non vengono mai aperti da un evento, nemmeno se la regola dice "aprilo".

## Regole per "guarda come faccio"

- Un segno rosso resta visibile finché guarda. Si ferma con "fatto", con Esc o dopo 10 minuti.
- Annota pulsanti premuti, app aperte e contenuto finale dei campi. Non registra i singoli tasti e non salva immagini.
- Campi password e app vietate restano fuori. Fuori anche una password resa visibile, i numeri di carta e i codici: li riconosce dal nome del campo o dal numero.
- Prima di salvare mostra i passi e chiede quali parti cambiano ogni volta, per esempio il nome del file.

## Base già pronta

- Claude Code comunica già le percentuali del piano (`rate_limit_event`, verificato il 23 dicembre 2026) e i token di ogni risposta.
- `Routines.cs` conserva richiesta e passi in file di testo.
- `Journal.cs` legge i campi prima e dopo. `watch` tiene d'occhio una finestra senza usare il modello.
- L'avvio con Windows esiste già (`autostart on`): senza, le routine a orario valgono solo a isola accesa.

## Prove su programmi veri (notte del 24 dicembre 2026)

File e pagine erano miei, creati per la prova. Poche ripetizioni: danno un'idea, non una statistica.

| Lavoro | Prima | Ora |
|---|---|---|
| Excel: somma di una colonna | 7,4 s | 2,7-3,6 s |
| Excel: ordinare le righe | 11,7 s | 5,7 s |
| Word: elenco puntato di tre voci | 16,5 s | 3,9 s |
| Impostazioni: quale versione di Windows | 14,5 s | 4,6 s |
| Esplora file: tre file in una cartella nuova | 34 s | 10-13 s |
| Pagina difficile (menu, calendario, cursore, trascinamento, suggerimenti) | 2 giuste su 4 | 8 giuste su 8, circa 26 s |
| Pagina web con 300 righe: un passo di scorrimento | 2,8 s | 0,9 s |
| Lista letta dopo lo scorrimento uguale a quella vera | 2 su 20 | 40 su 40 |
| Premere "Open" in una riga lontana di una lista di 200 | 6 giuste su 6, mediana 19,5 s | 6 giuste su 6, mediana 8,8 s |

Cause trovate: dopo un avviso i numeri degli elementi ripartivano da 1 e indicavano altro; un pulsante di Office premuto senza mouse teneva la tastiera; in Esplora file l'elenco dopo "incolla" era letto troppo presto; un suggerimento sotto un campo non veniva scelto. Nel browser, chiedere quali parti del testo sono visibili (`GetVisibleRanges`) lo bloccava fino a 15 s sulle pagine lunghe, e le posizioni nuove arrivano solo circa 0,55 s dopo lo scorrimento (misurato in Brave).

Siti pubblici veri, sola lettura (Wikipedia, GitHub, MDN, documentazione di Python): 24 risposte giuste su 24, di solito 5-7 s. Nel confronto della lista di 200 righe, in alcuni giri della versione vecchia si era aperto il selettore dei profili di Brave: parte del ritardo viene da lì.

### App complesse, 24 dicembre

Una prova per riga, Claude da solo, file controllati leggendoli.

| Compito | Risultato |
|---|---|
| Word: titolo in stile Titolo 1, frase, tabella 3x3, salvataggio | Giusto, 39 s. Il testo scritto subito dopo la scelta dello stile andava perso: i riquadri degli stili tenevano la tastiera. Corretto: 3 prove su 3, prima 0 su 2 |
| Blender: sfera a X = 3 accanto al cubo, salvataggio | Giusto, 111 s e 82 passi: Blender ignorava le lettere scritte. Ora lì ogni lettera è un tasto: 56 s e 23 passi (la seconda volta Blender ricordava già la cartella) |
| Dinosauro, Claude da solo con la 0.4.1 | 2.408 punti in una partita |
| Geometry Dash: guardare un video di Stereo Madness, poi giocarlo | Video guardato e capito, 10% al massimo (1% prima). La prima volta Claude aveva disegnato la zona attorno al cubo: ora il PC la sposta da solo davanti. Oltre servono salti da un blocco all'altro, e una regola sola non basta |
| Aprire Calcolatrice, Paint, Orologio, Strumento di cattura, Mappa caratteri: chiuse, dietro, ridotte | 15 su 15 |

### Giochi, mattina del 24 dicembre

| Gioco | Risultato |
|---|---|
| Dinosauro di Chrome, regole con la zona 4 pixel troppo bassa | Da 18 s a oltre 80 s a partita: ora il PC trova da solo la linea del terreno e tiene la zona sopra |
| Dinosauro, 0.4.1, regole scritte a mano con 150 ms di anticipo | Cinque partite: 3.700, 1.519, 1.300, 1.580 e 1.589 punti. Quattro fermate dal tempo, una persa. Prima, stesse regole con 90 ms: da 40 a 52 s a partita. Tre cause: soglia cieca mentre il giorno sfuma nella notte, salto intero con un altro ostacolo vicino, anticipo troppo corto |
| Dinosauro, Claude da solo | Quattro partite da 45 a 57 s, record 1.602 (prima della correzione 182 e 1.506) |
| Snake su playsnake.org, Claude da solo | 3.740, 370 e 2.095 punti |
| chess.com contro il bot Martin (250), come ospite | Vinta, matto alla mossa 31, 7 minuti |
| Geometry Dash, Stereo Madness | Giocato 4,5 minuti; percentuale della sessione non rilevata |

Trovato giocando: `open` diceva "ok" anche quando la finestra non arrivava, e il testo finiva altrove; una risposta con `see` ripetuto durava 32 s; gli avvisi sui cookie venivano accettati, ora si rifiutano.

## 0.5: comandi dal telefono

Rinviati dopo una revisione: [studio](piano-telefono.md). Il lavoro che segue è nel [piano 0.5](piano-0.5.md).

## Fuori dal piano

- **Modelli 5.6:** rimandati per scelta dell'utente.
- **Geometry Dash** (`src/Dash.cs`): fermo.
