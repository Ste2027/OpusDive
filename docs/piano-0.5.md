# Piano 0.5: più affidabile, e Minecraft

Scritto il 24 dicembre 2026 dopo il confronto con due subagenti, uno su Minecraft e uno sul resto. I punti sul codice sono stati controllati; le stime sono segnate come tali. Approvato dall'utente lo stesso giorno.

## Risultati

| Passo | Stato | Misurato | Non ancora provato |
|---|---|---|---|
| 1. Mai "fatto" se non è sicuro | Fatto (`src/Proof.cs`) | Controlli con finestre che si infilano e testi non leggibili: superati | I 30 compiti con Claude vero e il confronto dei tempi |
| 2. Conferme | Fatto | 12 controlli su 12: testo e finestra mostrati, bozza cambiata rifiutata | Bozze vere in Discord, WhatsApp e Gmail |
| 6. Musica e volume | Fatto (`src/AppSound.cs`) | Dal vivo sotto 0,2 s | |
| 7. Testo selezionato | Fatto (`src/Selected.cs`) | 15 controlli su 15 sulla finestra di prova, appunti invariati | Word, PDF e Discord |
| 8. Routine rifatte dal PC | Fatto (`src/Replay.cs`) | 6 passi in 0,8 s; 10 su 10 con la finestra spostata | Le 5 routine in programmi veri |
| 9. "Continua" | Fatto (`src/Unfinished.cs`) | 17 controlli su 17, con un compito interrotto a metà | 10 compiti veri con Claude |
| 10. Trova un file | Fatto (`src/FileFinder.cs`) | 26 file su 30 nei primi cinque, 2-3 s per ricerca | Aprire la cartella con il file evidenziato |

## Ordine

| Passo | Tipo | Lavoro | Fatto quando |
|---|---|---|---|
| 1. Mai "fatto" se non è sicuro | Migliora | Medio | 30 compiti con finestre che rubano il fuoco, avvisi in ritardo e campi sbagliati: nessun falso "fatto", tempo mediano al massimo +10% |
| 2. Conferme che mostrano che cosa parte | Migliora | Piccolo | Bozze in Discord, WhatsApp e Gmail: testo e finestra giusti, bozza cambiata rifiutata |
| 3. Minecraft: misura e correzioni | Migliora | Piccolo | Tabella con 3 mondi, 3 prove ciascuno; costo per domanda al minuto 10 entro il 20% di quello al minuto 1 |
| 4. Minecraft: guardia e gesti | Aggiunge | Grande | 18 gesti riusciti su 20 per tipo; piccone di pietra in metà del tempo |
| 5. Minecraft: secondo Claude che pianifica | Aggiunge | Medio | Su un piccone di ferro, tempo o fallimenti giù del 20% rispetto al passo 4 |
| 6. Musica e volume delle singole app | Aggiunge | Piccolo-medio | 20 frasi, meno di 300 ms dopo la trascrizione, il gioco resta davanti |
| 7. Domande sul testo selezionato | Aggiunge | Piccolo | Word, browser, PDF e Discord: 20 selezioni giuste su 20, appunti di Windows invariati |
| 8. Routine rifatte dal PC | Migliora | Medio | 5 routine per 10 volte con finestre spostate: nessuna azione sbagliata |
| 9. "Continua" dopo uno stop | Migliora | Piccolo-medio | 10 compiti interrotti a metà: nessuna azione ripetuta |
| 10. Trova un file | Aggiunge | Medio | 30 file noti: quello giusto nei primi cinque |

## 1. Mai "fatto" se non è sicuro

`Engine.Misread` risponde "tutto bene" anche quando non riesce a leggere il campo. Molti degli ultimi difetti erano di questo tipo: testo finito altrove, "ok" detto troppo presto.

- Prima di scrivere si segnano finestra e campo; dopo si confrontano. Tre esiti: riuscito, posto sbagliato, non verificato.
- Se un passo non verificato precede `done`, Claude rivede lo schermo una volta. Costo: al massimo una risposta in più, solo nel dubbio.

## 2. Conferme

Oggi per l'Invio in una chat la conferma non mostra il messaggio. Deve mostrare testo e finestra, rileggerli dopo il sì e annullare se sono cambiati. Se l'app non li fa leggere, lo dice.

## 3-5. Minecraft con due Claude

| Ruolo | Chi | Che cosa fa |
|---|---|---|
| Mani | Sonnet 5.5 low | Guarda e sceglie il prossimo gesto. L'unico che dà ordini ai tasti |
| Stratega | Opus 5.5 medium | Scrive meta e prossime tappe. Chiamato all'inizio, a ogni tappa e dopo un problema, al massimo ogni 2-3 minuti |
| Guardia | Il PC, senza Claude | Se la vita scende lascia i tasti e mette in pausa, poi Claude decide a mondo fermo |

- **Perché non tre Claude che guardano a turno:** nella simulazione al massimo 8 punti in più al doppio del consumo, e ognuno non sa che cosa fanno gli altri.
- **Ordini vecchi:** ogni domanda ha un numero. Dopo un allarme, una morte o una correzione le risposte con un numero più basso si buttano.
- **Gesti del PC:** girati verso, scava finché il blocco cambia, cammina per N blocchi, mangia, posa. Camminare è il più difficile: tratti di circa 8 blocchi e stop se si scende.
- **Correzioni già individuate:** `hold` si ferma a 5 s; dopo 5 errori di fila si passa a Opus e non si torna più indietro (`src/Agent.cs:654`); la cronologia cresce per tutta la partita; il quarto di giro vale 250, 360 o 600 secondo dove si legge.
- **Prova economica prima del passo 5:** un piano scritto una volta da Opus e messo negli appunti, 3 prove con e 3 senza. Se non cambia nulla, il secondo Claude non serve.
- **Consumo stimato, non misurato:** con i gesti circa un terzo di oggi, perché servono meno domande. Lo stratega da solo aggiunge circa il 6-14%.
- **Serve il sì dell'utente** per cambiare impostazioni di gioco (sottotitoli, righe di F3, campo visivo) e per creare mondi di prova.
- **Limiti:** solo schermo, mouse e tastiera; mondi in locale, niente server.
- **In generale:** i gesti diventano "tieni premuto finché la zona cambia", utili in altri giochi 3D lenti.

## Lasciati fuori

- Geometry Dash: fermo su richiesta dell'utente.
- Comandi dal telefono: rinviati, vedi `piano-telefono.md`.
- Più Claude che guardano lo schermo di continuo: consumo troppo alto per il guadagno misurato.
