# Comandi dal telefono: studio, rinviato

**Rinviato il 24 dicembre 2026 dopo una revisione.** Problemi trovati:

- **Con HTTP un comando si può falsificare.** Chi è nella stessa rete e può modificare il traffico può cambiare il JavaScript della pagina e rubare la chiave. La firma ferma solo chi ascolta.
- **Un ospite può spegnere il servizio** con cinque firme sbagliate.
- **Il collegamento può rompersi** se il router cambia l'indirizzo del PC.
- **PC bloccato o in sospensione:** non previsto, ed è proprio il caso di chi sta sul divano.
- **Senza routine salvate la pagina sarebbe vuota.**

Da valutare prima: Remote Control di Claude Code, che usa TLS e non apre porte. Mai provato con OpusDive. Dal telefono si potrebbero però scrivere richieste libere e raggiungere altri strumenti, come il terminale, senza le conferme di OpusDive. Le trascrizioni restano sui server di Anthropic.

Studio del 24 dicembre 2026. Niente è ancora costruito: serve il sì dell'utente, perché per la prima volta OpusDive ascolterebbe qualcosa che arriva da fuori.

## Che cosa cambia per chi lo usa

Dal telefono, a casa, sul divano: apri una pagina, vedi le tue routine, ne tocchi una e il PC la fa. Vedi a che punto è, il resoconto, e un pulsante rosso che ferma tutto.

## Come

1. "Collega il telefono": l'isola mostra un codice QR. Vale due minuti e una volta sola.
2. Il telefono apre la pagina, servita dal PC sulla rete di casa. Nessun servizio esterno, nessuna app da installare.
3. Da lì in poi il telefono è riconosciuto. "Quali telefoni sono collegati?" e "scollega il telefono" lo gestiscono.

## Che cosa può fare il telefono

| Può | Non può |
|---|---|
| Avviare una routine già salvata sul PC | Scrivere richieste libere |
| Vedere passi e resoconto dell'ultimo compito | Vedere lo schermo |
| Fermare tutto | Approvare un passo rischioso |
| Vedere promemoria e timer | Creare orari, eventi o routine |

I passi rischiosi (inviare, pagare, eliminare, terminale) chiedono conferma sul PC, come adesso. Se al PC non c'è nessuno, vale no.

## I pericoli e la risposta

| Pericolo | Risposta |
|---|---|
| Un altro apparecchio in casa, o un ospite nel Wi-Fi, manda comandi | Senza la chiave del QR ogni richiesta è rifiutata. La chiave sta nella parte dell'indirizzo dopo `#`, che il browser non manda mai in rete |
| Qualcuno ascolta il Wi-Fi e ripete una richiesta | Ogni richiesta è firmata con la chiave (HMAC-SHA256) e porta un numero che vale una volta sola |
| Una pagina aperta nel browser del PC o del telefono manda richieste di nascosto | Senza firma non passano. Si controllano anche `Origin` e `Host` |
| Tentativi a raffica | Dopo 5 firme sbagliate si spegne e lo dice |
| Porta aperta anche fuori casa | Ascolta solo su un indirizzo privato della rete segnata come privata in Windows. Su una rete pubblica resta spento |
| Il telefono viene rubato | "Scollega il telefono" sul PC cancella la chiave |

Spento all'inizio. Quando è acceso, l'isola mostra un segno.

## Limiti tecnici trovati

- **Niente HTTPS senza avvisi.** Un certificato fatto in casa fa comparire un allarme sul telefono. Con HTTP il contenuto della pagina (nomi delle routine, resoconto) si può leggere da chi è nella stessa rete. Chi può modificare il traffico può anche rubare la chiave (vedi sopra).
- **Con HTTP il browser non offre `crypto.subtle` né il microfono.** La firma va scritta in JavaScript nella pagina; per dettare si usa la tastiera del telefono.
- **Windows chiede il permesso per il firewall** alla prima accensione. Deve darlo l'utente.
- **Fuori casa non funziona.** Servirebbe un servizio in mezzo: escluso.

## Passi

| Passo | Fatto quando |
|---|---|
| 1. Server minimo su `TcpListener`, solo rete privata, con firma e numeri usa e getta | Richieste senza firma, ripetute, con firma sbagliata o troppo grandi: tutte rifiutate nei test |
| 2. Collegamento con QR e "scollega" | Il QR vecchio o già usato non funziona |
| 3. Pagina: routine, stato, resoconto, stop | Provata da un telefono vero dall'utente |
| 4. Revisione della sicurezza prima di pubblicare | Nessun punto aperto |

## Da decidere con l'utente

1. Va bene solo in casa e solo con le routine salvate?
2. Va bene il rischio dell'HTTP descritto sopra, oppure meglio HTTPS con l'avviso da accettare una volta?

## Idea dell'utente per il prototipo (24 dicembre 2026)

Un'app con una grafica curata, a pulsanti grandi con le icone dei programmi, come uno Stream Deck. Toccando un'icona non si apre solo il programma: OpusDive chiede che cosa fare.

| Tocco | Che cosa mostra | Poi |
|---|---|---|
| Spotify | "Che cosa vuoi ascoltare?" con le scelte | Il PC fa partire la musica |
| Steam | "Che gioco vuoi?" con la libreria | Il PC avvia il gioco |
| Minecraft | "Che cosa vuoi fare?" con testo libero, per esempio "batti il gioco" | OpusDive gioca |

- **Notifiche sul telefono:** promemoria, routine finite e altro.
- **Pulsanti rapidi:** pausa, brano successivo, volume.

Da risolvere prima di costruirla: le richieste libere dal telefono erano escluse per sicurezza, quindi servono un collegamento cifrato e conferme sul PC per i passi rischiosi. Le notifiche fuori dalla pagina aperta richiedono un'app vera o un servizio in mezzo.
