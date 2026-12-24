# App per il telefono

Costruita il 24 dicembre 2026, spenta finché non si collega un telefono. **Mai provata con un telefono vero né attraverso Tailscale.** Lo studio precedente (pagina sulla rete di casa in HTTP) è stato scartato: chi può modificare il traffico poteva cambiare la pagina e rubare la chiave.

## Come si collega

1. Tailscale, gratuito, sul PC e sul telefono, con lo stesso accesso. Lo installa e lo collega l'utente.
2. "Collega il telefono": l'isola chiede il permesso, poi mostra un codice QR (cinque minuti, un solo telefono).
3. Telefono e isola mostrano quattro cifre. Si preme Consenti solo se sono uguali.

Su iPhone la pagina va prima aggiunta alla schermata Home, poi si incolla il codice: solo lì arrivano le notifiche (iOS 16.4 o più recente).
"Quali telefoni sono collegati?" li elenca, "scollega il telefono" li toglie tutti e chiude la strada.

## Che cosa può fare il telefono

| Può | Non può |
|---|---|
| Avviare un gioco Steam installato o una routine salvata | Approvare un passo rischioso: si conferma solo al PC |
| Scrivere una richiesta, anche in sottofondo | Creare orari, eventi, routine o ricordi |
| Musica: pausa, avanti, indietro, volume | Vedere lo schermo |
| Aggiungere e vedere promemoria | Chiedere qualcosa a PC bloccato (musica e Ferma sì) |
| Fermare tutto, ricevere notifiche | Correggere un compito già in corso |

## Sicurezza

| Pericolo | Risposta |
|---|---|
| Qualcuno in rete manda richieste | Il server ascolta solo su `127.0.0.1`. La strada è Tailscale, cifrata e aperta ai soli dispositivi dell'utente |
| Un altro dispositivo della stessa rete Tailscale | Ogni richiesta è firmata con una chiave ECDSA P-256 creata dal telefono, che non si può leggere. Il PC ha solo la parte pubblica |
| Una richiesta viene ripetuta | Ora (±60 s) e numero usa e getta sono dentro la firma |
| Qualcuno indovina o ruba il codice | 128 bit, una volta sola, cinque tentativi, e il sì al PC con le quattro cifre |
| Una pagina web estranea chiama il server | Host e Origin controllati, nessun cookie |
| L'indirizzo è aperto a tutta Internet (Funnel) | OpusDive non apre la strada e rifiuta quelle richieste |
| Tailscale mostra già altro a quell'indirizzo | OpusDive non lo tocca |
| Le notifiche passano da Google o Apple | Testo cifrato sul PC (RFC 8291). Il servizio vede che arriva qualcosa, non cosa |
| Un indirizzo di notifica falso verso la rete di casa | Solo i servizi noti di Google, Apple, Mozilla e Microsoft |

Con l'HTTPS di Tailscale il nome del PC finisce nel registro pubblico dei certificati.

## Da provare

- Un telefono vero: codice QR, tessere, notifiche con app chiusa. Android o iPhone non è ancora deciso.
- `tailscale serve` su questo PC: il programma c'è, l'accesso no.
- Il contatto dichiarato ad Apple e Google è un indirizzo generico: Apple potrebbe rifiutarlo.
- Spotify: playlist e ricerca dentro l'app richiedono un'app registrata e Premium. Per ora si scrive cosa ascoltare.
