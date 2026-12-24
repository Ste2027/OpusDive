# Piano: riflessi

Scritto il 23 dicembre 2026. Le tappe sono in ordine: ognuna serve alla successiva e si può usare da sola.

## Dove si perde il tempo oggi

| Fase | Tempo misurato |
|---|---|
| Guardare una parte dello schermo (fino a 960x540) | 3,5 ms |
| Guardare quasi tutto lo schermo (1600x800) | 7 ms |
| Azione, reazione della finestra e nuova lettura | circa 114 ms |
| Risposta di Claude Haiku a un comando semplice | 500-800 ms |
| Decisione di Claude in un gioco, con immagine | circa 2.500 ms |

Occhi e mani sono già veloci. Il ritardo è la decisione. Immagini più piccole o Haiku, nelle prove fatte, non l'hanno ridotto.

**Idea di base:** Claude decide che cosa fare e scrive la regola, il PC la esegue da solo centinaia di volte al secondo. Snake funziona già così.

## Tappe

### 1. Banco di prova (fatto)

`opusdive.exe reflex-bench`. Luce: 10 ms. Note: 60 su 60, errore medio 1,5 ms. Bersagli: 20 ms.

Una pagina locale con giochi piccoli: luce che si accende, ostacoli da saltare, palla da seguire, note a tempo. Misura il ritardo vero tra pixel e tasto.

- **Fatto quando:** un comando stampa ritardo mediano, caso peggiore e punteggio di ogni gioco.
- **Perché prima:** senza misura non si sa se le tappe dopo migliorano qualcosa.

### 2. Regole "quando succede questo, premi quello" (fatto)

Comandi `when` e `react`. Dinosauro di Chrome a 280 Hz: con regole scritte a mano tre partite da circa 500, 2.122 e 1.422 punti. Claude da solo, a schermo intero: cinque partite da 297, 419, 293, 493 e 1.232 punti. Obiettivo di 3 su 5 non ancora raggiunto.

Nuovo comando per Claude, per esempio: quando in questa zona compare qualcosa di scuro, premi spazio. Più regole insieme, con pausa minima tra due pressioni e una condizione di fine.

- **Giochi:** dinosauro di Chrome, tessere del piano, prove di riflessi, giochi a tempo semplici.
- **Fatto quando:** reazione mediana sotto 30 ms sul banco di prova e dinosauro oltre 1.000 punti in 3 partite su 5. Il dinosauro è raggiunto il 24 dicembre 2026: 5 su 5, con regole scritte a mano.

### 3. Anticipo (in parte)

La velocità viene misurata, e il PC trova da solo muso, testa e millisecondi giusti giocando più partite. Mancano Flappy Bird e la prova a velocità doppia.

Il PC misura la velocità degli oggetti e il ritardo del gioco, poi preme prima invece che dopo. La taratura del ritardo esiste già nel giocatore di Geometry Dash.

- **Giochi:** gli stessi della tappa 2 quando accelerano, Flappy Bird.
- **Fatto quando:** sul banco di prova l'errore di tempo resta sotto 15 ms anche a velocità doppia.

### 4. Seguire un bersaglio

Il PC trova un oggetto per colore o forma, ne prevede la posizione e ci porta il mouse o la barra.

- **Giochi:** Pong, Breakout, palloncini da colpire, giochi di mira per allenarsi da soli.
- **Fatto quando:** in Pong prende almeno 95 palle su 100 sul banco di prova.

### 5. Imparare a tentativi

Il giocatore di Geometry Dash (`src/Dash.cs`) è a metà: ha imparato 48,6 s di Stereo Madness, ma rigiocando tutto di fila si ferma a circa 21,7 s.

- **Da fare:** agganciare i salti a ciò che si vede sullo schermo (tappa 2) invece che al solo orologio, così il tempo non scivola. Riconoscere la fine del livello. Spiegare il comando a Claude.
- **Fatto quando:** Stereo Madness finito in modalità normale.
- **Dopo:** stesso metodo per altri giochi con livelli sempre uguali.

### 6. Minecraft: gesti automatici

Claude dà la meta, il PC fa il gesto intero e torna a chiedere solo se qualcosa va storto.

- **Gesti:** scava finché il blocco si rompe, cammina e salta gli ostacoli, abbatti l'albero, mangia quando la fame è bassa, allontanati quando la vita scende.
- **Fatto quando:** da mondo nuovo a piccone di pietra in metà del tempo di oggi, misurato prima e dopo su 3 mondi.
- **Rischio:** è la tappa più difficile. Dallo schermo non si legge tutto, e luce e texture cambiano.

### 7. Claude scrive un piccolo giocatore

Per un gioco nuovo Claude combina zone, regole, anticipo e bersagli in un file di testo. Lo prova, guarda dove ha perso, lo corregge e lo salva negli appunti del gioco.

- **Sicurezza:** solo blocchi già pronti (guardare, premere, muovere), nessun codice libero, nessun accesso a file o rete.
- **Fatto quando:** un gioco mai visto migliora il punteggio tra la prima e la quinta partita senza aiuto.

### 8. Riflessi nell'uso normale

- **Voce:** la prima azione arriva dopo circa 3 s in una frase da 6,5 s. Obiettivo: sotto 2 s.
- **Finestre a sorpresa:** avvisi e caricamenti riconosciuti dal PC, senza chiedere a Claude.
- **Gesti ripetuti:** le routine già riuscite ripartono senza ripensare ogni passo, e Claude interviene solo se lo schermo è diverso.

## Valide per tutte le tappe

- `Esc` ferma sempre. Se l'utente prende il mouse, il PC lascia subito i tasti.
- Nelle app vietate i riflessi non partono.
- Solo giochi in locale o da soli. Niente partite online contro altre persone: sarebbe scorretto e può portare al ban.
- Solo schermo, mouse e tastiera: nessuna modifica ai giochi e nessuna lettura della loro memoria.
- Ogni tappa ha un test simulato e una prova dal vivo. I numeri vanno nel README solo se misurati.

## Lasciati fuori per ora

- **Rete neurale locale sulla scheda video** per riconoscere gli oggetti: utile forse per Minecraft, ma pesante da distribuire. Da valutare dopo la tappa 6.
- **Cattura dello schermo più veloce (DXGI):** farebbe risparmiare pochi millisecondi su circa 2.500. Conviene solo se il banco di prova mostra che manca proprio quello.
