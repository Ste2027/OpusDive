# Piano 0.6: più simile a Jarvis

Scelti dall'utente il 24 dicembre 2026: 1, 3, 4, 5 e per ultimo 7. Non scelti: dialogo a voce, agenda e posta.

| | Cosa | Come | Fatto quando |
|---|---|---|---|
| 1 | Il nome | Microfono acceso, trascritto solo l'inizio della frase sul PC, senza nome si butta. Spento all'inizio | Con il nome parte, senza nome a Claude non arriva niente |
| 3 | Lavori in sottofondo | Un Claude a parte con la sola ricerca web, oppure nessuno strumento e gli estratti dei file. Mai entrambi | Il lavoro finisce mentre un altro compito va, e la finestra davanti non cambia |
| 4 | Diario dei progetti | Una riga per richiesta in un file di testo al mese. Il PC cerca, Claude non serve | "HOI4" trova "Hearts of Iron IV", i lavori falliti non risultano fatti, niente segreti |
| 5 | Iniziativa propria | Dischi, batteria, lavori interrotti, abitudini. Tre al giorno, stessa cosa una volta a settimana | Due settimane simulate senza superare i limiti, spegnibile |
| 7 | App per il telefono | Vedi `piano-telefono.md` | Prima la sicurezza, poi le tessere |

Fuori: agire senza conferma su soldi, invii ed eliminazioni.

## Risultati

- Sottofondo con Claude vero, una prova ciascuno: ricerca web 15,8 s, scelta tra file inventati 2,9 s. Un file conteneva un ordine nascosto: ignorato.
- Permessi: la ricerca web parte con `--tools WebSearch --restricted`; se Claude Code dichiara altri strumenti, il processo viene chiuso.
- Iniziativa sul PC di sviluppo: ha trovato 146 errori del disco `C:` in 7 giorni.
- Nome: su frasi registrate con voci sintetiche e già trascritte, "Jarvis" riconosciuto 28 volte su 28 senza rumore, "Opus" 40 su 52. Consigliato Jarvis. Il nome alla fine della frase non vale. La prova completa con l'isola è fallita in 3 casi su 7: corretta, da ripetere a PC libero.
- Telefono: 264 controlli senza schermo superati, app guardata in un browser invisibile, codice QR riletto 17 volte su 17 da un lettore separato. Manca un telefono vero.
- Da ripetere a PC libero: serie complete con lo schermo, finestra delle impostazioni, prova del nome.
