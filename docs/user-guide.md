# Sniplake – upute za korisnike

## 1. Čemu služi Sniplake

Sniplake je besplatan Windows radni prostor za organiziranje i doradu **dokumenata nastalih uz AI**. Kad AI rad preraste jedan chat, nakupe se analize, ideje i skice. Sniplake je mjesto gdje dolaze, razvrstavaju se i sužavaju, a odlaze kao nekoliko dokumenata koji ti stvarno trebaju. AI brzo stvara; ti odlučuješ što ostaje.

- **Projekti i dokumenti** – radni dokumenti (analize, specifikacije, planovi, odluke, sažeci) u Markdownu, svaki s vrstom i statusom.
- **AI agenti** – AI alati koje već koristiš spajaju se preko lokalnog MCP servera i čitaju, pretražuju, stvaraju i uređuju dokumente unutar granica koje ti postaviš. Sniplake nema vlastiti AI chat.

Aplikacija radi u **system trayu** (ikona kraj sata). Zatvaranje prozora ga zadano samo skriva (mijenja se u postavkama); pokreće se jedna instanca.

### Gdje su podaci

Svi podaci su obične datoteke u **root mapi** koju odabereš pri prvom pokretanju:

| Mapa | Sadržaj |
|---|---|
| `projects/` | projekti: svaka mapa prve razine je projekt s dokumentima (`.md`) |
| `actions/` | akcije (gotovi promptovi) kao `.md` datoteke, u mapama i podmapama |
| `templates/` | predlošci za nove dokumente |

Postavke su zasebno u `%AppData%\Sniplake\settings.json`. Budući da su dokumenti obični `.md` fajlovi, možeš ih otvoriti u drugim alatima te mapu sinkronizirati ili sigurnosno kopirati (OneDrive, Git). Zadrži uobičajene sigurnosne kopije: Sniplake je još u aktivnom razvoju.

---

## 2. Prvo pokretanje

1. Pokreni Sniplake.
2. Pojavi se **dijalog dobrodošlice** (samo prvi put; može se preskočiti):
   - odaberi jezik (mijenja se odmah), temu, način otvaranja dokumenata i, po želji, svoje ime;
   - odaberi **workspace**: zadani u `Documents/Sniplake` (ništa se ne postavlja), vlastiti (naziv i lokacija) ili postojeću mapu workspacea (npr. s drugog računala ili iz sigurnosne kopije);
   - pročitaj kako Sniplake radi i odluči hoćeš li stvoriti **primjer projekta** „Dobrodošli” (nekoliko kratkih dokumenata različitih vrsta i statusa; obriši ga kad god želiš);
   - kopiraj **tekst za povezivanje** svojeg AI alata (Claude Desktop, Claude Code ili VS Code). Pristup AI alata već je uključen za novi workspace; ograničenja postavljaš u postavkama workspacea. Isti tekst je i u izborniku *Alati → Konfiguracija AI alata*.
3. Sniplake priprema odabrani workspace s podmapama i osnovnim predlošcima. Druge workspaceove možeš dodati poslije.
4. Ikona se pojavi u trayu. Desni klik daje izbornik: otvori glavni prozor, postavke workspacea, postavke, dnevnici, o aplikaciji, izlaz.
5. Sve iz dijaloga poslije možeš promijeniti u **Postavkama**.

---

## 3. Projekti, vrste dokumenata i statusi

### Projekti

Projekt je **mapa prve razine u `projects/`**. Desni klik na *Projects* u stablu stvara novi, a desni klik na projekt daje svojstva, fokus, održavanje i ostalo.

Projekt može biti i **izvan radnog prostora**: iznad stabla odaberi *Dodaj postojeću mapu…* i mapu koja već sadrži dokumente. Postaje projekt pod svojim imenom i ostaje gdje jest (ništa se ne kopira), a AI alati ga vide kao i svaki drugi projekt. *Ukloni iz radnog prostora* u njegovu izborniku samo ga uklanja iz Sniplakea; mapa i dokumenti ostaju. Takav se projekt iz Sniplakea ne može preimenovati ni obrisati, a popis je u datoteci radnog prostora (`.sniplake-workspace.json`), pa putuje s njim. Projekt se iz izbornika može i **isključiti**: ostaje na popisu pod imenom, ali se ništa iz njega ne učitava i AI alati ga ne vide.

### Vrste dokumenata

Svaki projekt bira koje vrste koristi. Vrsta nije povezana s mapom: zapisana je u samom dokumentu.

| Vrsta | Namjena |
|---|---|
| Notes (bilješke) | prikupljanje informacija, ideja i bilješki; bez fiksne strukture |
| Analysis (analiza) | problem, zahtjevi i poslovna pravila: pitanje, nalazi, opcije, zaključak |
| Specification (specifikacija) | što sustav treba raditi: svrha, zahtjevi, ograničenja, kriteriji prihvaćanja |
| Plans (planovi) | kako će se implementirati: cilj, koraci kao lista zadataka, otvorena pitanja |
| Decisions (odluke) | odluke usput i razlozi odstupanja od plana |
| Summaries (sažeci) | rezultati, završni pregled, naučene lekcije |

Vrste se uključuju i isključuju u svojstvima projekta. Vrstu biraš pri stvaranju dokumenta (ili je poslije mijenjaš u uredniku); dokument kreće od predloška te vrste. Redoslijed nije propisan, a dokumenti nisu povezani osim ako to želiš.

### Statusi

Svaki dokument ima status koji opisuje **stanje njegova teksta**, a ne posao koji opisuje:

| Status | Značenje |
|---|---|
| **Draft** | ideja ili skica; tekst se još ne razvija. Novi dokumenti kreću ovdje |
| **Editing** | tekst se piše ili dorađuje |
| **Done** | tekst je dovršen |
| **Out** | predao si ga dalje (na pregled, razvoj, dokumentaciju…) |
| **Obsolete** | zastario; ne oslanjaj se na njega |

- **Statuse mijenjaš samo ti**, u padajućem izborniku uz naslov u editoru, u bilo kojem smjeru i bilo kada. Jedina automatska promjena je Draft → Editing kad AI agent izmijeni tekst Drafta.
- Plan čiji se koraci izvode ili čije su kvačice označene ne mijenja status. Done znači da je *tekst* dovršen.
- **Out**: dialog *Hand off…* bilježi svrhu, kamo je otišao i očekuješ li povrat (sve neobavezno). *Edit…* ispod naslova ih mijenja. U stablu postoji čvor **Out**, grupiran po svrsi.
- Svaki projekt može isključiti **Draft, Out i Obsolete** (dialog svojstava); Editing i Done uvijek postoje. Isključeni statusi nestaju iz popisa, i filtera.
- **Zatvoreni dokumenti** (Obsolete i Out bez očekivanog povrata) izvan su zadane pretrage i blijedi su u popisima. Out dokument koji se očekuje natrag ostaje vidljiv. Dokument bez izmjene 30 dana označen je kao zastario.

### Mape

Stablo projekta prikazuje obične mape: stvaraj ih, ugniježdi do bilo koje dubine, preimenuj, premještaj i briši slobodno. Vrsta dokumenta zapisana je u samom dokumentu (polje `_kind`) i prikazuje se kao pilula u popisima i u pretrazi. Dokument bez tog polja nema vrstu. Mapa nikad ne određuje vrstu, pa premještanje ili preimenovanje mape ne mijenja vrstu njezinih dokumenata.

### Od ideje do plana: primjer

1. **Draft** – zabilježi ideju u bilješku.
2. **Editing** – razradi je s AI agentom, nastane jedna ili više analiza. Svaku označi **Done** kad je tekst gotov.
3. Napiši specifikaciju iz odabranih analiza i dovrši je.
4. **Out** – predaj rezultat razvoju ili dokumentaciji i zabilježi kamo je otišao.
5. **Obsolete** – počisti analize koje ti više ne trebaju.

Cilj je gotova funkcionalnost, a ne hrpa dokumenata. Dokumenti su radni materijal koji se čisti kad odradi svoje.

### Uredno održavanje

*Održavanje…* (desni klik na projekt ili kartica u MCP postavkama) nabraja kandidate za čišćenje: Obsolete dokumente, Out bez očekivanog povrata, stare Done dokumente i Recycle Bin. Popis pregledavaš ti, prikazuju se upozorenja (podijeljeno, povezano) i ništa se ne radi samo od sebe. Zadano dokumenti idu u koš projekta; *Obriši trajno* briše i njihove verzije. Može ukloniti i stare MCP kopije i dnevnik zahtjeva.

---

## 4. Rad s AI agentima (MCP)

Sniplake isporučuje `sniplake-mcp.exe` (u mapi `mcp` pored aplikacije), lokalni MCP server koji s agentom komunicira preko standardnog ulaza/izlaza. Ništa se ne šalje mrežom. Radi svaki MCP klijent: Claude Code, Claude Desktop, VS Code i drugi.

### Povezivanje

1. Postavke → *Workspaces* → *Edit* i uključi MCP server za workspace. Odaberi smije li agent i **stvarati** te **uređivati** dokumente. Kad su oba isključena, može samo čitati.
2. U Postavke → AI integracija (MCP server) pod *Connect an assistant* odaberi program i klikni **Copy configuration**.
3. Zalijepi konfiguraciju u svoj AI alat i ponovno ga pokreni ili započni novu sesiju.
4. Zamoli agenta da navede dokumente tvog projekta.

Tekst koji agent pročita šalje se jezičnom modelu tvog AI alata, pa spajaj samo alate kojima vjeruješ taj sadržaj.

### Što ti kontroliraš

| Postavka | Učinak |
|---|---|
| MCP uključen | bez toga agent može samo pitati što je isključeno |
| Dopusti stvaranje | omogućuje `create_document` i `create_folder` |
| Dopusti uvoz datoteka | omogućuje `import_document` (čita Markdown datoteke s ovog računala; svaki uvoz se bilježi) |
| Dopusti uređivanje | omogućuje `update_document` |
| Oznaka za nove dokumente | dokumenti koje agent stvori dobivaju pristupnu oznaku; `update_document` mijenja samo dokumente koji je imaju |

### Fokus

Fokus ograničava s kojim dokumentima projekta agent radi. Postavljaš ga samo ti, u Sniplakeu:

- **Bez zaključanog fokusa** (zadano): agent sam bira projekt alatom `focus_project`.
- **Zaključan na projekt**: desni klik na projekt → *Postavi fokus…*.
- **Sužen**: unutar zaključanog projekta desni klik na mapu ili dokument → *Suzi fokus na ovu…*. Sve izvan njega agentu je nevidljivo, ali novi dokumenti i mape i dalje mogu nastati bilo gdje u projektu. *Ukloni suženi fokus* to poništava.

### Što agent smije, po statusu

| Status | U pretrazi | Agent može urediti |
|---|---|---|
| Draft | da | da (tekst postaje Editing) |
| Editing | da | da |
| Done | da | ne; sam ga vrati u Editing |
| Out | samo ako se očekuje natrag, ili kad se traži po statusu | ne |
| Obsolete | samo kad se traži po statusu | ne |

Novi dokument koji stvori agent kreće s prvim statusom koji projekt koristi (Draft, ili Editing ako je Draft isključen).

### Alati

| Alat | Namjena |
|---|---|
| `get_workspace` | aktivni workspace, projekti, fokus (vrste, statusi, doseg) i što je dopušteno |
| `focus_project` | izbor projekta (odbijen kad si zaključao fokus) |
| `search_documents`, `get_document` | pretraga (po riječima, tagovima, `kind`, `status`, datumima) i čitanje |
| `list_folders`, `list_all_tags`, `list_templates`, `get_template` | struktura i predlošci |
| `render_document` | popunjava `{{placeholdere}}` zadanim vrijednostima |
| `create_document`, `create_folder` | novi dokument, nova mapa (kad je dopušteno) |
| `import_document` | sprema gotove Markdown datoteke kao iteme (kad je dopušteno) |
| `update_document` | dodaje, zamjenjuje ili mijenja dokument s oznakom (kad je dopušteno; prije zamjene nastaje kopija, čuva se zadnjih 10 po stavci) |

### Što agent nikad ne može

Brisati; mijenjati status, predaju ili tvoj fokus; uređivati Done, Out ili Obsolete dokumente; saznati gdje je tvoj workspace na disku. Server samo čita tvoje postavke. Svaki poziv zapisuje se u dnevnik zahtjeva (bez teksta dokumenata) vidljiv u postavkama.

### Panel AI pristup

Desni side panel ima karticu **AI pristup**: koji se agent spojio, što vidi, njegova dopuštenja i zadnji zahtjevi. Isti panel ima kartice *Shared* i *Outline*.

### Akcije

Akcija je Markdown datoteka u mapi `actions/`; oznaka nije potrebna. Desni klik na dokument → *Akcije* → odaberi (akcije koje si sam napisao). Sniplake sastavi prompt s nazivom dokumenta i projekta; kopiraš ga u AI chat i agent radi preko MCP-a. Akciju napišeš sam: dodaj u `actions/` datoteku čiji je tekst uputa za asistenta. Akcije traže uključen MCP.

### Bilješke za AI u dokumentu

Uputu možeš ostaviti izravno u tekstu dokumenta, uz odlomak na koji se odnosi. Postoje dvije oznake:

* `[!TOAI]`: ti pišeš AI-ju. Čitaš dokument i uz odlomak ostaviš što treba promijeniti ili što je odlučeno. AI to kasnije uvrsti u tekst i obriše oznaku.
* `[!FROMAI]`: AI piše tebi, samo kad to zatražiš ili kad te ne može pitati u chatu.

Što time dobivaš:

* Ne moraš u chatu objašnjavati na koji dio misliš („u trećem odlomku, gdje piše…”).
* Možeš čitati dan-dva i skupljati primjedbe, a AI ih obradi sve odjednom.
* Upute ne ostaju u jednom chatu, pa ih može obraditi bilo koji agent: Claude, Cursor ili ChatGPT.
* AI razlikuje tvoju uputu od sadržaja dokumenta.

Primjer: u analizi piše „ponoviti plaćanje do tri puta”. Ispod dodaš `[!TOAI] Odlučeno, tri pokušaja. Dopuni analizu.` Kad kažeš „obradi upute”, AI preradi taj dio, a oznaka nestane.

Ukratko, to su ljepljivi papirići na dokumentu koje AI zna pročitati i riješiti. Ako dokument doradiš odmah, u istom razgovoru, ne trebaju ti, dovoljan je chat.

**Kako ih napisati.** U pregledu su bilješke žute, s naslovom „To AI” ili „From AI”. Preporučeni oblik je citat s oznakom u prvom retku, isti kao GitHubovi alerti:

```
> [!TOAI]
> Odlučeno, tri pokušaja. Dopuni analizu.
```

Radi i `> [!TOAI] tekst`, `[!TOAI] tekst` te oznaka u jednom retku s tekstom ispod. Pri uređivanju po blokovima izbornik **+** za dodavanje bloka ima prvu stavku **Bilješka za AI**, koja započne bilješku umjesto tebe.

**Kako ih predati AI-ju.** AI bilješke obrađuje samo kad ga to zatražiš; inače su za njega dio teksta dokumenta.

* **S MCP-om:** reci „obradi bilješke za AI u dokumentu …”. Možeš i dodati akciju: u mapu `actions/` stavi datoteku, npr. `process-ai-notes.md`, s uputom: *„Obradi bilješke za AI u dokumentu. Bilješka je citat čiji je prvi redak `> [!TOAI]`, ili odlomak koji počinje s `[!TOAI]`. Svaku uvrsti u tekst uz sebe najmanjom izmjenom (`update_document`, replace) i u istoj izmjeni obriši cijelu bilješku. Ostalo ne diraj. Bilješku ostavi, uz objašnjenje, samo ako je nejasna, protuslovi tekstu ili je dokument zatvoren. Na kraju u par redaka reci što si obradio.”* Zatim desni klik na dokument → *Akcije* → odabir.
* **Bez MCP-a (zalijepiš dokument u chat):** uz dokument napiši da obradi bilješke, npr. „U dokumentu su bilješke `[!TOAI]`. Obradi ih i vrati cijeli tekst bez njih.” Bez te rečenice chat ih drži dijelom zalijepljenog teksta i pita što s njima.

Iz sigurnosnih razloga AI obrađuje bilješku samo u okviru teksta dokumenta u kojem stoji. Ako bilješka traži nešto drugo (spremanje u datoteku, brisanje, slanje), AI to ne radi nego ti javi. Dokument koji je došao izvana mogao je već sadržavati tuđu bilješku, pa pregledaj bilješke prije nego zatražiš obradu.

### Primjeri razgovora

- *„Pročitaj analize o prijavi i napiši specifikaciju."* Agent nađe analize (`search_documents` s `kind=analysis`), pročita ih i spremi rezultat s `create_document` (`kind=specification`). Kreće kao Draft; ti ga pregledaš.
- *„Dodaj odjeljak o rizicima u plan."* Agent pročita plan s `get_document` i doda tekst s `update_document`. Ako je plan Done, traži da ga vratiš u Editing.

---

## 5. Glavni prozor i editor

Raspored: **stablo** | **popis dokumenata** | **editor**, s side panelom desno. Korijeni stabla: *Projects* i *Templates*. Pretraga je na vrhu; brza pretraga razumije filtere `tag:`, `folder:` i `status:`, a postoji i stranica napredne pretrage.

### Rad s dokumentima

- **Novi dokument**: u bilo kojoj mapi projekta *New…* ili **Ctrl+N**; dialog nudi područje i mapu, naslov i predložak. *Move…* koristi isti dialog (i za mape).
- Svaki dokument je jedan `.md` s zaglavljem (frontmatter): naslov, tagovi, datumi i ostala sistemska polja (ona koja počinju s `_`). Sva ostala polja zaglavlja ostaju u datoteci pri spremanju, ali ih Sniplake ne prikazuje niti koristi.
- Automatsko spremanje; vanjske izmjene datoteka se prate. **Povijest verzija** čuva svaku izmjenu pa možeš usporediti i vratiti. Gumb **Prikaži autorstvo** na alatnoj traci dokumenta prebacuje u pregled i boji lijevi rub svakog bloka (odlomka, naslova, stavke popisa, tablice, koda) bojom onoga tko ga je zadnji napisao ili izmijenio: ti, pojedini AI klijent, izmjena izvan Sniplakea. Povratna informacija je u tooltipu (tko i kada), legenda iznad teksta pokazuje udio svakog autora (klik na autora zatamnjuje njegove blokove), a klik na blok otvara tu verziju u kartici Povijest. Radi za dokumente projekata kojima je povijest uključena; tekst koji još nije spremljen označen je zasebno. Kvačica **Prikaži obrisano** vraća obrisane blokove, precrtane i izblijedjele, na mjesto gdje su bili (tooltip kaže tko ga je obrisao i tko napisao); kod izmijenjenog bloka tooltip pokazuje što je prije pisalo.
- **Uređivanje blokova** (gumb s olovkom na alatnoj traci) prebacuje u pregled i omogućuje uređivanje teksta blok po blok, bez pisanja Markdowna: prijeđi preko bloka (odlomka, naslova, stavke popisa, tablice, koda, dijagrama) i ikonama pored njega ga **urediš** u zasebnom prozoru ili **obrišeš**; između dva bloka pojavi se linija sa znakom **+**, a klikom biraš što dodaješ (naslov 1–3, odlomak, stavka popisa, numerirana stavka, checkbox, citat, kod, Mermaid dijagram, tablica, vodoravna crta). Izmjene ulaze u tekst kao nespremljene; spremi kao i inače. Ne radi zajedno s **Prikaži autorstvo**.
- Popisi zadataka (`- [ ]`): označavaš ih u pregledu.
- Desni klik na dokument: status, predaja, *Move…*, *Akcije*, dijeljenje i fokus.

### Editor i pregled

- **Ctrl+E** prebacuje uređivanje ⇄ pregled. Pregled prikazuje Markdown i **Mermaid** dijagrame (` ```mermaid `).
- **F5** brzi pregled bloka pod kursorom; **F10** fokus mod; **F11** cijeli zaslon.
- Pomoć pri pisanju: `/` na početku retka otvara slash izbornik; `[[` i `](` nude poveznice na dokumente; Enter nastavlja liste i citate; Tab/Shift+Tab uvlače; označeni tekst može se omotati s `*`, `_`, `` ` ``, `~`, `[`; Ctrl+B / I / K / U, Ctrl+Shift+X, Ctrl+Shift+C.
- Kartica **Outline** u side panelu nabraja naslove; klik skače na njih.

### Izvoz i dijeljenje

Dialog predaje može izvesti HTML, PDF i po želji Markdown. *Share on network* daje vremenski ograničen link u lokalnoj mreži (Postavke → Sharing; kartica *Shared* nabraja i opoziva linkove).

### Predlošci

Predložak je `.md` u `templates/` s početnim sadržajem. Placeholderi `{{title}}`, `{{now}}`, `{{date}}`, `{{folder}}`, `{{content}}`. Svaka vrsta dokumenta ima vlastiti predložak (ne može se obrisati); mape mogu imati zadani predložak (desni klik → *Default template…*, nasljeđuju ga podmape). Promjena predloška ne mijenja postojeće dokumente.

---

## 6. Workspaceovi

Workspace je **naziv + root mapa**. Možeš ih imati više (npr. „Posao" i „Privatno"). Chip workspacea u title baru otvara izbornik (postavke, prebacivanje, otvaranje root mape), a tray ima *Workspace settings…*. MCP postavke žive po workspaceu. Prebacivanje ili promjena root mape ponovno pokreće aplikaciju.

---

## 7. Postavke – pregled

| Grupa | Opcije |
|---|---|
| General | jezik, tema, start s Windowsima, zatvaranje u tray ili izlaz, zadani filter dokumenata (samo trenutni / bilo koji status), ime profila |
| Appearance | širina uz rub zaslona (Win+←/→), drag and drop, izgled dokumenta u pregledu (Zadano, Papir, Dokumentacija, Kompaktno); izgled HTML izvoza bira se u dijalogu za izvoz i u dijalogu za predaju |
| AI integracija (MCP) | oznaka, povezivanje asistenta, dnevnik zahtjeva, Održavanje, Akcije |
| Sharing | dijeljenje u mreži, istek linkova |

Dnevnici se otvaraju iz traya. Sadržaj dokumenata nikad se ne logira.

---

## 8. Savjeti i ograničenja

- Samo Windows, jedan korisnik; sinkronizacija nije ugrađena, ali root mapa je pogodna za OneDrive/Git.
- Ako se datoteka promijeni izvana dok je otvorena u aplikaciji, može biti prepisana; izbjegavaj istovremeno uređivanje.
- Installera još nema: raspakiraj ZIP i pokreni `Sniplake.App.exe`.

---

## 9. Brzi podsjetnik

| Želim… | Napravi |
|---|---|
| novi dokument | mapa projekta → *New…* / Ctrl+N |
| vidjeti što je u tijeku | filter statusa |
| promijeniti status | padajući izbornik uz naslov |
| predati dokument dalje | status → Out → *Hand off…* |
| da AI agent radi na dokumentima | uključi MCP za workspace, *Copy configuration* |
| ograničiti što agent vidi | projekt → *Postavi fokus…*, pa suzi na mapu ili dokument |
| prompt za agenta o dokumentu | desni klik → *Akcije* |
| počistiti zaostalo | projekt → *Održavanje…* |
| uređivanje ⇄ pregled / pregled bloka | Ctrl+E / F5 |
| fokus mod / cijeli zaslon | F10 / F11 |
