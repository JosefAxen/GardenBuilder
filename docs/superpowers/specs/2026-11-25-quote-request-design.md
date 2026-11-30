# Offertförfrågan (11a) – design

Delprojekt 11a i [färdplanen](../plans/2026-11-13-roadmap.md). Källan för regler är [docs/design.md](../../design.md):
"Kundens flöde" steg 6, "Säljarens flöde i admin", "Prissättning och offertflöde" och "Säkerhet och integritet".
Designversioner kommer från [delprojekt 4](2026-11-16-garden-design-design.md), prisberäkningen från
[delprojekt 5](2026-11-15-pricing-design.md). Utseendet följer [DESIGN.md](../../../DESIGN.md).

## Syfte

Offertförfrågan är slutet på kundens resa och början på säljarens arbete. Kunden ska kunna skicka sin design med
kontaktuppgifter, och säljaren ska kunna ta emot den, se exakt vad kunden såg (design och pris) och hålla ordning på
ärendet tills det är vunnet eller förlorat.

Delprojekt 11 delas i två (Josefs val 2026-11-25):

- **11a (det här):** egna mått i editorn, förfrågan med kontaktuppgifter, uppdateringar till samma ärende, säljarens
  ärendelista och ärendevy med statusar.
- **11b (senare):** säljaren justerar designen i 3D, markerar verifierade mått (± 5 %), skapar offerten som radlista
  med giltighetstid och skickar den som PDF.

Efter 11a kan riktiga kunder skicka förfrågningar och en säljare kan ta hand om dem. Offerten skriver säljaren i sitt
vanliga program tills 11b finns.

## Mål

- Kunden kan mäta ytor och linjer på själva delen i editorn. Delen får exakt den storleken och märks "eget mått", så
  att priset för den delen får spannet för kundens mått (± 15 % i dag) i stället för ± 30 %.
- Kunden skickar en förfrågan med namn, e-post, telefon (frivilligt), trädgårdens adress, hur den vill bli kontaktad
  och ett frivilligt meddelande.
- Förfrågan fryser designversion och prisbild. Senare prisändringar i katalogen påverkar inte ärendet.
- Kunden kan fortsätta ändra och skicka en uppdatering, som läggs till i samma ärende som en ny version.
- Säljaren ser nya och uppdaterade ärenden i en lista i admin, öppnar ett ärende och ser kontaktuppgifter, designen i
  3D (bara visning), prisraderna, säkerhetsnivån och versionerna.
- Säljaren flyttar ärendet mellan statusarna, och varje byte loggas med vem och när.

## Icke-mål

- Säljarens ändringar i 3D, verifierade mått, offert som radlista och PDF (11b).
- E-post till kund eller säljare. Ingen e-posttjänst är vald; säljaren kontaktar kunden själv.
- Att mäta tomten. Tomtritningen med två mått hör till delprojekt 12.
- Kundens flöde med de sex stegen och e-postlänken för att fortsätta (delprojekt 12). Förfrågan nås från editorn.
- Radering och export av ärenden (delprojekt 13). Ärendet byggs så att det går att radera per kund.
- Tilldelning av ärenden till en viss säljare. Alla säljare ser alla ärenden.

## Anti-mål

- Ett ärende som visar något annat än kunden såg när den skickade: annan design, andra priser eller andra mått.
- "Eget mått" på en del vars storlek inte stämmer med måttet. Då är det smalare spannet ett löfte utan grund.
- Kontaktuppgifter som syns för någon annan än inloggad personal, eller som hamnar i loggar.
- En uppdatering från kunden som skriver över det säljaren redan har tittat på.
- En kund som tror att priset är bindande.

## Vägval

| Fråga | Valt | Bortvalt | Skäl | Beslutat av |
| --- | --- | --- | --- | --- |
| Uppdelning | 11a nu, 11b sedan | Allt i ett | Kunder kan skicka och säljare ta emot tidigare. Säljarens 3D-redigering får strykas enligt design.md. | Josef |
| Egna mått | Nu, i 11a | Vänta till 12 | Kunden ska kunna få ett snävare pris direkt. | Josef |
| Var kunden mäter | På delen i editorn | En lista i förfrågan | 3D-bilden och priset stämmer alltid överens, och kunden kan mäta när som helst. | Josef |
| Efter skickad förfrågan | Kunden kan ändra och skicka uppdatering till samma ärende | Designen låses | Kunder kommer på saker efteråt; alla versioner sparas. | Josef |
| Kontakt | Formulär: namn, e-post, telefon frivilligt, adress, kontaktsätt, meddelande | Bara e-post | E-post behövs för offerten, adress för platsbesöket, telefon om kunden vill. | Josef |
| Prisbild | Hela uppskattningen sparas som den var (rader, delsummor, total, moms, säkerhetsnivå) | Spara prislistan och räkna om | Enklare, och ärendet visar alltid exakt det kunden såg. | Claude |
| Säljarens 3D-vy | Samma editor i visningsläge | Stillbild | Editorn finns, och läget behövs i 11b. | Claude |
| Eget mått i scenen | Fältet `measured` på ytor och linjer (scenformat 4) | Bara märkningen | Servern kan kontrollera storleken, och säljaren ser vad kunden skrev. | Claude |

## Hur det fungerar

### Egna mått (scenformat 4)

`SurfaceElement` och `LineElement` får fältet `measured` (decimal, m² för ytor, meter för linjer, null när kunden inte
har mätt). `SceneDocument.CurrentFormatVersion` går från 3 till 4. Dokument från äldre versioner läses och får
`measured = null`. Typerna i webben genereras om (`gen:scene`).

Regler, som servern kontrollerar när designen sparas (samma kontroll som andra scenregler, `CheckScene`):

- `measured` finns bara när `measurementSource` är `customer`, och `customer` på en yta eller linje kräver `measured`.
- `measured` är större än 0 och högst 10 000 (m² eller m).
- Delens verkliga yta (polygonen) eller längd (summan av sträckorna) avviker högst 1 % från `measured`.
- Punkter, byggnader och tomten kan inte ha `customer` från kunden i 11a. (`verified` sätts bara av säljaren, 11b.)

I editorn:

- När kunden väljer en yta eller en linje visar rutan för den valda delen dess storlek, "ca 42 m²" eller "ca 18 m",
  och fältet "Jag har mätt" med enheten. Visas bara för delar som prissätts: nya delar och befintliga som tas bort.
  Befintliga som behålls kostar inget och får inget mätfält.
- När tomten lutar gör ett eget mått inte priset snävare (design.md: en lutande tomt gör ytor och längder ett steg
  osäkrare). Mätfältet finns ändå, eftersom säljaren har nytta av måttet, men under det står "Tomten lutar, så priset
  blir inte snävare av ett eget mått. Säljaren mäter vid platsbesöket." Påminnelsen i förfrågan visas inte då.
- Kunden skriver ett tal och bekräftar (Enter eller knappen "Spara mått"). Delen skalas likformigt runt sin mittpunkt
  (ytans tyngdpunkt, linjens mittpunkt längs sträckan) tills storleken stämmer, och märks `customer` med `measured`.
  En yta skalas med roten ur kvoten, en linje med kvoten.
- Kommandot heter `measure` och går att ångra som alla andra.
- Om den skalade delen hamnar utanför tomten (samma regel och tolerans som när man flyttar) görs ingenting, och fältet
  visar till exempel "Gräsmattan blir för stor för tomten." Talet ligger kvar så att kunden kan rätta.
- Fältet "Ta bort mått" sätter tillbaka `estimated` och tar bort `measured` utan att ändra formen.
- Om kunden ändrar formen på annat sätt (drar i ett hörn, flyttar en punkt) blir delen `estimated` igen och `measured`
  tas bort, i samma steg. Att flytta hela delen behåller måttet.
- Delar med eget mått får en liten märkning i rutan: "Eget mått: 38 m²".
- Prisraden visar redan spannet per säkerhetsnivå; inget annat ändras i prisberäkningen.

### Förfrågan i editorn

En knapp "Skicka förfrågan" i editorns verktygsrad (accentfärg) öppnar en panel. Knappen är avstängd tills designen
är sparad, som "Skapa drömbild".

Panelen visar:

- Prisspannet och texten "Priset är ungefärligt. Den bindande offerten kommer från säljaren."
- En påminnelse när delar som kan mätas har uppskattade mått: "3 av 5 delar har uppskattade mått. Mät gärna innan du
  skickar, så blir priset säkrare." Bara ytor och linjer som prissätts räknas (nya och befintliga som tas bort), och
  påminnelsen visas inte när tomten lutar.
- När delar saknar artikel eller har en artikel som har utgått (prisberäkningen räknar dem som `missing`): "2 delar
  finns inte längre i sortimentet. Byt ut dem innan du skickar." Knappen är avstängd tills de är utbytta, så att ett
  ärende aldrig har ett pris som utelämnar något kunden ser i 3D.
- Formuläret:

  | Fält | Krav |
  | --- | --- |
  | Namn | krävs, 1–100 tecken |
  | E-post | krävs, giltig adress, högst 254 tecken |
  | Telefon | frivilligt, 6–20 tecken av siffror, mellanslag, +, - |
  | Gatuadress | krävs, högst 100 tecken |
  | Postnummer | krävs, fem siffror (mellanslag tillåtet) |
  | Ort | krävs, högst 60 tecken |
  | Kontaktsätt | E-post eller Telefon; Telefon kräver ett telefonnummer |
  | Meddelande | frivilligt, högst 2 000 tecken |

- Knappen "Skicka förfrågan", och under den texten "Vi använder dina uppgifter bara för att kontakta dig om din
  trädgård och din offert." Ingen kryssruta: kunden ber själv om att bli kontaktad. Den fullständiga integritetstexten
  kommer i delprojekt 13 och stäms av med företagets jurist.
- Efter svaret visar panelen "Tack! Din förfrågan är skickad. Säljaren hör av sig via
  e-post" (eller "telefon").

Kontaktuppgifterna fylls i från förra förfrågan när kunden skickar en uppdatering, och kan ändras.

Efter skickad förfrågan visar editorn en rad "Förfrågan skickad [datum]". Kunden kan fortsätta ändra. Om arbetskopian
har ändrats sedan senaste förfrågan heter knappen "Skicka uppdatering". När ärendet har statusen Offert skickad, Vunnen
eller Förlorad är knappen avstängd med texten "Offerten är skickad. Kontakta säljaren för ändringar."

Felmeddelanden på svenska för varje kod från servern (ogiltigt fält, design som inte går att spara, ärendet stängt för
uppdateringar, ingen åtkomst).

### På servern: modulen Leads

Modulen `Leads` (finns, tom) äger ärendena i schemat `leads`.

**Data**

- `quote_cases`: id, kundens id, trädgårdens id, designens id, status, skapad, senast uppdaterad, kontaktuppgifterna
  (senaste inskickade), läst av personal (tidpunkt eller null).
- `quote_requests`: id, ärendets id, nummer (1, 2 …), designversionens id och nummer, prisbilden (jsonb), skickad,
  kontaktuppgifterna som de var vid just den förfrågan.
- `quote_case_events`: id, ärendets id, tidpunkt, typ (`submitted`, `updated`, `status-changed`, `opened`), personalens
  id eller null, från-status och till-status.

En designs ärende är högst ett (unikt index på designens id). Första förfrågan skapar ärendet, nästa lägger till en
förfrågan i samma ärende.

**Prisbild.** Pricing exponerar en ny metod i `IPriceEstimates` som returnerar hela uppskattningen som ett kontrakt
(`PriceSnapshot`: rader med typ, text, mängd, enhet och spann; delsummor; total; moms; säkerhetsnivå; antal saknade
artiklar; tidpunkt). Leads sparar den som jsonb och visar den precis som den sparades. Ingen omräkning.

**Skicka förfrågan:** `POST /api/gardens/{gardenId}/quote-requests` med designens id och kontaktuppgifterna.

1. Kunden måste äga trädgården och designen (samma kontroll som drömbilden: designens kund mot `ICurrentCustomer`).
2. Kontaktuppgifterna valideras med reglerna ovan. Fel ger 400 med en kod per fält.
3. Om ärendet finns och har status Offert skickad, Vunnen eller Förlorad: 409 `case-closed`.
4. Om arbetskopian inte har ändrats sedan senaste förfrågans version (samma revision): 409 `no-changes`.
5. Arbetskopians scen kontrolleras (`ISceneCheck`); en ogiltig scen ger 400 `invalid-scene`. En scen där
   prisberäkningen har saknade eller utgångna artiklar ger 409 `missing-articles` med antalet.
5b. Gränser mot skräp, tills delprojekt 13 bygger det riktiga skyddet: högst 5 förfrågningar per kund och dygn
   (räknat i `quote_requests`) ger annars 429 `too-many-requests`, och ett dolt fält som människor inte fyller i
   (honungsfälla) ger ett svar som ser lyckat ut men inget sparas.
6. `IDesignVersions.CreateAsync(designId, QuoteRequest)` fryser versionen. Priset räknas på den frysta versionens
   scen, inte på arbetskopian, så att version och pris alltid hör ihop.
7. Ärendet skapas eller uppdateras, förfrågan och händelsen sparas i en transaktion. En uppdatering sätter "läst av
   personal" till null, så att ärendet visas som uppdaterat. Statusen ändras inte: ett ärende som är Under arbete
   eller Platsbesök bokat stannar där, och märket "Uppdaterad" kommer från "läst av personal".
8. Svar 201 med ärendets id, förfrågans nummer och datum.

Två samtidiga förfrågningar för samma design får inte skapa två ärenden (unikt index, och den andra blir en
uppdatering eller `no-changes`).

**Kundens vy av sitt ärende:** `GET /api/gardens/{gardenId}/quote-requests` ger senaste förfrågans datum, nummer,
status som kunden får se (Skickad eller Offert skickad/avslutad), om arbetskopian har ändrats sedan dess, och senast
inskickade kontaktuppgifter (för att fylla i formuläret). Inga interna anteckningar finns ännu, men kunden ser aldrig
händelseloggen.

**Säljarens endpoints**, alla med policyn `StaffPolicies.Staff`:

- `GET /api/admin/quote-cases?status=…` – lista, nyast uppdaterad först: status, namn, ort, adress, total (låg–hög),
  säkerhetsnivå, senast uppdaterad, ny eller uppdaterad (ej läst), antal förfrågningar. Sidor om 50.
- `GET /api/admin/quote-cases/{id}` – allt om ärendet: kontaktuppgifter, förfrågningar med prisbild och versionsnummer,
  händelser med personalens namn. Att öppna sätter "läst av personal" och loggar `opened` (högst en gång per
  person och förfrågan).
- `GET /api/admin/quote-cases/{id}/requests/{number}/scene` – den frysta versionens scen, för 3D-vyn.
- `POST /api/admin/quote-cases/{id}/status` med ny status. Alla byten mellan de sex statusarna är tillåtna (säljaren
  kan rätta ett misstag), men byte till samma status ger 409. Bytet loggas med personalens id.

Statusarna i data: `new`, `in-progress`, `site-visit-booked`, `quote-sent`, `won`, `lost`. Svenska namn: Ny, Under
arbete, Platsbesök bokat, Offert skickad, Vunnen, Förlorad.

### I admin: Förfrågningar

En ny flik "Förfrågningar" i admin, först i raden, med en räknare för ej lästa ärenden ("3 nya").

**Listan:** en tabell med status (märke), namn, ort, prisspann, säkerhetsnivå och senast uppdaterad. Ej lästa ärenden
har en punkt och märket "Ny" eller "Uppdaterad". Filter på status, standard "Öppna" (allt utom Vunnen och Förlorad).

**Ärendevyn:**

- Överst: namn, status med knapp för att byta, kontaktuppgifter med `mailto:` och `tel:`, föredraget kontaktsätt,
  adress, kundens meddelande.
- 3D-vyn av vald förfrågans version i editorn i visningsläge: kameran går att styra, inget går att välja för ändring,
  inga verktyg, ingen sparning. Mätmärkningen ("Eget mått: 38 m²") syns när säljaren klickar på en del.
- Prisbilden som tabell: rader, delsummor, total, varav moms, säkerhetsnivå.
- Versionerna: "Förfrågan 1, 22 nov" och "Uppdatering 2, 24 nov", med prisskillnaden mot förra. Säljaren väljer vilken
  som visas; den senaste är förvald.
- Historiken: tidpunkt, händelse och vem.

Utseendet följer Plantskolan (tokens och komponenter i `src/web/src/ui`).

### Integritet och loggning

- Kontaktuppgifterna är personuppgifter. De lagras bara i `leads`-schemat och visas bara för inloggad personal och för
  kunden som skickade dem.
- Loggar och felmeddelanden innehåller ärendets id, aldrig namn, e-post, telefon eller adress.
- Statusbyten loggas i `quote_case_events` (design.md: administrativa åtgärder loggas).
- Radering per kund (delprojekt 13) ska kunna ta bort ärenden, förfrågningar och händelser med kundens id; därför bär
  ärendet kundens id.

## Verifiering

- Enhetstester: skalningen (yta och linje, mittpunkten står still, storleken stämmer), scenregeln för `measured`,
  uppgraderingen från format 3, valideringen av kontaktuppgifter.
- Integrationstester: skicka förfrågan (ärende, version, prisbild), uppdatering till samma ärende, `no-changes`,
  `case-closed`, någon annans trädgård, en prisändring i katalogen efteråt som inte ändrar ärendet, två samtidiga
  förfrågningar, statusbyte med logg, att kunden inte når admin-endpoints.
- Webbtester: mätfältet, ångra, utanför tomten, att dra i ett hörn tar bort måttet, formuläret och dess fel,
  "Skicka uppdatering", ärendelistan och statusbytet.
- Flödet i den riktiga appen: mät en gräsmatta, skicka förfrågan, se ärendet i admin, byt status, ändra designen och
  skicka uppdatering, se "Uppdaterad" och båda versionerna.

## Beslut efter granskningen

En fristående granskare läste dokumentet innan det godkändes. Det här är besluten om dess frågor:

- **Lutande tomt (Claudes beslut):** regeln i prissättningen står kvar. Mätfältet förklarar att priset inte blir
  snävare, och påminnelsen döljs.
- **Skräp (Claudes beslut):** en gräns på 5 förfrågningar per kund och dygn och en honungsfälla, tills delprojekt 13.
- **Saknade artiklar (Claudes beslut):** förfrågan stoppas tills delarna är utbytta.
- **Uppdatering och status (Claudes beslut):** statusen står kvar; bara "läst av personal" nollställs.
- **Integritetstext vid förfrågan (Josefs beslut):** en kort text under knappen, ingen kryssruta.
- **Mätfält på behållna delar (Claudes beslut):** bara delar som prissätts kan mätas och räknas i påminnelsen.

## Kvar åt byggaren

- Exakt placering av mätfältet och förfrågningspanelen i editorns layout, inom DESIGN.md.
- Hur editorns visningsläge stängs av på bästa sätt (en flagga i editorns tillstånd eller en egen komponent som
  återanvänder scenen).
- Namnen på kontraktet för prisbilden och endpoints utöver de som står här.
