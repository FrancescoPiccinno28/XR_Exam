# Sorgenti LaTeX della documentazione

Questa cartella contiene i due documenti richiesti dalla traccia d'esame, in LaTeX:

| File | Documento |
|---|---|
| `documentazione_tecnica.tex` | README tecnico: architettura, moduli, modalità, controlli, configurazione, log, build (circa 13 pagine) |
| `nota_progettuale.tex` | Nota progettuale: motivazione del task e delle scelte di adattamento (2 pagine; la traccia ne ammette al massimo 3) |
| `preambolo.tex` | Pacchetti e stili comuni ai due documenti (incluso con `\input{preambolo}`) |

## Compilare su Overleaf

1. **New Project → Upload Project**: carica i tre file `.tex` (oppure uno zip della cartella).
2. **Menu → Settings**:
   - **Compiler**: `pdfLaTeX`, che è quello predefinito;
   - **Main document**: `documentazione_tecnica.tex` oppure `nota_progettuale.tex`, a seconda di quale vuoi compilare.
3. **Recompile**. L'indice si sistema dopo la seconda compilazione; Overleaf la fa da solo.

Per avere entrambi i PDF, compila un documento, scaricalo, cambia il *Main document* e ricompila. In alternativa, crea due progetti Overleaf, ciascuno con il proprio documento più `preambolo.tex`.

Non servono immagini né pacchetti esterni: gli schemi sono disegnati con TikZ dentro i file.

## Stile

Stile LaTeX classico (classe `article`, titoli neri, tabelle `booktabs`, schemi TikZ in bianco e nero). I pacchetti usati sono tutti inclusi in TeX Live, quindi già disponibili su Overleaf:

- `babel` (italiano), `lmodern`, `microtype`, `geometry`;
- `tabularx`, `xltabular`, `booktabs`, `enumitem`;
- `listings`, `amsmath`, `tikz`;
- `caption`, `url`, `hyperref`.

## Cosa aggiornare dopo la build

- **`documentazione_tecnica.tex`, sezione «Build»**: è scritta come procedura da seguire. Se cartella o nome dell'eseguibile cambiano, va aggiornata.
- **Sezione «Limiti noti»** e **sezione 7 della nota**: elencano come ancora aperta la fase di preparazione senza indicazione visiva. Se viene sistemata prima della consegna, va tolta. Gli strumenti di taratura sono già spenti di default.
- **Data**: è nel comando `\date{...}` della documentazione tecnica e nell'intestazione della nota progettuale.
