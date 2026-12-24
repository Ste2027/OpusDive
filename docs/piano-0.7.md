# Piano 0.7: le serate al PC

Nato il 24 dicembre 2026 da tre consulenti (chi lo usa ogni giorno, un ingegnere critico, un esploratore dei prodotti altrui) che hanno prima proposto da soli e poi giudicato le liste degli altri. Da scegliere con l'utente.

| | Cosa | Come | Fatto quando | Lavoro |
|---|---|---|---|---|
| 1 | Niente va perso | Il salvataggio sicuro (`src/Store.cs`) anche per routine, appunti, diario e app bloccate; ogni giorno una copia su un altro disco fisico | Ogni file rovinato in dieci punti: non si perde niente | piccolo |
| 2 | Non disturba il gioco | Le richieste che usano il mouse, dal telefono o a orario, aspettano se c'è uno schermo intero. Sul telefono "Lo faccio quando esci" con "Adesso". A PC in uso, dieci secondi di avviso | 10 richieste durante uno schermo intero: la finestra davanti non cambia mai, poi partono tutte in ordine | piccolo o medio |
| 3 | Giochi a voce | "Jarvis, avvia HOI4": dall'elenco di Steam, senza Claude. Due giochi simili: chiede quale | 20 modi di dirlo, mai un gioco sbagliato | piccolo |
| 4 | Risposte che restano sul telefono | Pagina con le ultime 20 risposte alle domande fatte dal telefono; la notifica apre quella giusta | Una risposta lunga si rilegge intera dopo aver chiuso l'app | piccolo |
| 5 | "Situazione" | Una sola risposta con promemoria, ricerche finite, orari saltati e lavoro interrotto: "Riprendo alle 18:10?" | Dopo un limite finto riprende una volta sola, senza ripetere passi | piccolo o medio |
| 6 | Impronta sul telefono | Le tessere restano libere, il testo libero chiede l'impronta (vale cinque minuti), controllata dal PC | Senza impronta il testo libero è rifiutato, le tessere funzionano | medio |
| 7 | Condividi con il PC | Dal menu Condividi di Android: prima link e testo, poi foto e PDF. Una cartella fissa, niente si apre da solo | 10 foto arrivano intere, un programma è rifiutato | medio |
| 8 | "Preparami lo studio" | App, schermo e posizione salvati con un nome e rimessi a posto con una frase | 28 volte su 30 giuste, metà con le app già aperte, niente chiuso | medio |

Ordine: 1 prima di tutto, perché 2, 4 e 5 salvano qualcosa. 2 e 3 insieme. 6 prima di 7: un telefono rubato e sbloccato oggi può far leggere la posta.

## Da misurare prima di decidere

- Quanti fotogrammi costa il nome durante un gioco: ogni frase sentita passa dalla scheda video. Se costa, il nome va in pausa a schermo intero.
- Quanto spesso Claude tarda oltre 5 secondi (`logs\slow.txt`). Solo se succede ogni giorno vale la pena chiedere a due processi insieme.

## Rimandati

- "Salva la clip": richiede la registrazione continua di un altro programma, che scriverebbe sempre su un disco. Oggi `C:` dà errori.
- "Cerchia e chiedi": lo strato dei disegni lascia passare i clic, serve un modo a parte.
- "Interrogami" sugli appunti: vicino al dialogo a voce che l'utente non vuole.
- "Perché lagga?" e "cosa avevo copiato?".

## No

- Registrare lo schermo tutto il giorno per ricordare.
- Lo schermo del PC in diretta sul telefono.
- Comandi da Telegram o Discord.

## Passo zero, già fatto

Difetti trovati dall'ingegnere nel codice della 0.6 e corretti lo stesso giorno (versione non ancora installata):

- Un programma si poteva avviare senza conferma dal pulsante OK di Esegui, dalla barra degli indirizzi e dall'elenco di Esplora file, e dal pulsante di un download. Ora chiede; provato con finestre vere.
- Un file rovinato cancellava promemoria, impostazioni o telefoni alla modifica dopo.
- Una richiesta in attesa nascondeva al telefono i promemoria successivi.
- Una richiesta dal telefono riportava davanti una finestra vecchia.
- Dopo la sostituzione dell'isola il telefono poteva restare scollegato.
- "Scollega il telefono" diceva "Fatto" prima di aver finito.
- Una ricerca chiesta dal telefono poteva non dare risposta.
- L'offerta di riprendere un lavoro arrivava prima della fine del limite, poi taceva per una settimana anche per altri lavori.
- Troppe copertine insieme venivano scartate.
