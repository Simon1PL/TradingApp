// generowanie spis treści: rozszerzenie `Markdown All in One` w VSCode, ctr+shift+p --> create table of contents. ctr+s też działa!
- [1. Przechowywanie danych](#1-przechowywanie-danych)
  - [1.1 Ceny instrumentów](#11-ceny-instrumentów)
    - [Pytanie, jak się liczy dzień dla akcji w różnych krajach, po prostu UTC? Bedzie sie zgadzało z danymi z innych miejsc?](#pytanie-jak-się-liczy-dzień-dla-akcji-w-różnych-krajach-po-prostu-utc-bedzie-sie-zgadzało-z-danymi-z-innych-miejsc)
  - [1.2 Użytkownicy i ich transakcje](#12-użytkownicy-i-ich-transakcje)
- [2. Zbieranie danych](#2-zbieranie-danych)
  - [2.1 Ceny instrumentów](#21-ceny-instrumentów)
  - [2.2 Ceny krypto](#22-ceny-krypto)
    - [TO DO](#to-do)
- [3. Podatek](#3-podatek)
- [4. Logowanie, nie potrzebne dopóki przechowywujemy dane usera lokalnie](#4-logowanie-nie-potrzebne-dopóki-przechowywujemy-dane-usera-lokalnie)
- [5. Notatki i tier lista spółek, w przyszłości, współdzielenie?](#5-notatki-i-tier-lista-spółek-w-przyszłości-współdzielenie)
- [6. Uruchamianie lokalne](#6-uruchamianie-lokalne)
  - [6.1 Backend (BE)](#61-backend-be)
  - [6.2 Frontend (FE)](#62-frontend-fe)
- [Słownik](#słownik)


TO DO:
Nasdaq dodac: ANT.US, SPCX.US
nadpisywac dane nowymi plikami az do godziny po 12 kolejnego dnia.
biezaca cena co 15 min?

# 1. Przechowywanie danych
## 1.0 Miejsce przechowywania danych
public const string MainDirectoryWithDataPath = "C:\\Users\\sxz04011\\Desktop\\Trade\\TradingApp\\Database";
Za zapis do bazy danych i plików odpowiada projekt `TradingApp.Persistence`.
## 1.1 Ceny instrumentów
Na ten moment pliki, wychodzą najłatwiej i najtaniej
Folder `Database`:
  -  `InstrumentsBaseInfo.db` - plik SQLite z wszytskimi wspieranymi instrumentami.
  -  `Instruments.db` - plik SQLite z instrumentami, zawiera dodatkowe kolumny `shortDescription`, `longDescription`, `categories` i więcej..
  - `dailyPriceHistory`: (na ten moment per dzień, może kiedyś będą częstsze).
  ### Pytanie, jak się liczy dzień dla akcji w różnych krajach, po prostu UTC? Bedzie sie zgadzało z danymi z innych miejsc?
    - `perInstrument`:
      - `<INSTRUMENT_ID>_<TICKER>.txt` - plik z cenami. Kolumny: `date` (YYYYMMDD), `endPrice`, `maxPrice`, `minPrice`, `startPrice`.
    - `perDay`:
      - `<DATE_YYYYMMDD>.txt` - plik z cenami wszystkich instrumentów z danego dnia. Kolumny: `instrumentId`, `ticker`(dla ludzi, program nie używa), `endPrice`, `maxPrice`, `minPrice`, `startPrice`.
  - `otherData.txt` - plik z małymi danymi potrzebnymi do działania aplikacji. Wiersze:
    - `<date_YYYYMMDDhhmmss>` - ostatnia data dla której pobrane są ceny dla instrumentów.
    - `<date_YYYYMMDDhhmmss>` - ostatnia data dla której pobrane są ceny dla instrumentów, ale krypto.
## 1.2 Użytkownicy i ich transakcje
Chcemy przechowywać to lokalnie, ale w przyszłości opcja żeby przechowywać to zdalnie dla chętnych. Lokalnie znaczy ze wczytujemy plik do pamięci przeglądarki? Przeglądarka moze zapisywać lokalnie pliki a nie w pamięci? Na telefonie zadziała?

# 2. Zbieranie danych
## 2.0 DB Migrations
Run this from TradingApp.Persistence:
`dotnet tool install --global dotnet-ef --version 9.0.16 --verbosity diag --ignore-failed-sources`
`dotnet ef migrations add <migration_name> --context <InstrumentsBaseInfoDbContext or InstrumentsPriceHistoryDbContext`
## 2.1 Ceny instrumentów
Dane pobieramy z `https://stooq.com/db/`. `https://stooq.com/db/h` - dane historyczne.
Projekt StockHistoryImporter --> Stooq --> DataImporter
  ### Jak zaimportować dane od zera historyczne:
  - Pobrać dane dzienne z `https://stooq.pl/db/h/` plus stworzyć pliki `ticker-name.csv` z danymi z 'Preferred folders structure' znajdującymi się ponieżej na tej stronie.
  - Zapisać pobrane pliki odpowiednio w `TradingApp\DownloadedFiles\PriceHistory\PerInstrument\<COUNTRY>\<EXCHANGE>\`.
  - Odaplić metode CalculateAndSaveInstrumentsBaseInfoFromStooqData w projekcie StockHistoryImporter.
  - Odaplić metode CalculateAndSaveInstrumentsPriceHistoryFromStooqHistoricalData w projekcie StockHistoryImporter. Może ona zająć dużo czasu.
  ### Uwagi:
  - Na ten moment pomijamy wszystkie instruments type `funds ...`, `stocks indicators`, `certificates`, `futures`, `options`, `pre-emptive rights`, `stocks indicators`, `stocks intl`, `structured products`, `market`, `cfds` oraz exchange `stooq`. Patrz `TryParseInstrumentType` i `TryParseExchange` w `InstrumentsInfoSaver.cs`. TO DO? może kiedyś na razie nie wydaje się potrzebne.
  - Brakujące na ten moment instrumenty: wszystkie poza `usa`, `pl` i `world` ze stooq; instrumenty z pliku `TradingApp\DownloadedFiles\PriceHistory\MissingInstrumentsThatAreInHistoricalData.txt`. TO DO: dodać brakujące.
  ### Wymagania:
  - .NET 9, Python 3.11 with numpy, cv2, easyocr
  - System plików do zapisu pobranych danych, więc np odpalanie w lambdzie odpada.
  - Playwright - for windows worked `npx playwright install`.
  - Python - skrypt czytający captcha. Paczki: numpy, easyocr. Nie uda się w lambdzie.
  - Browser path, używamy realnej przeglądarki żeby nas nie blokowało.
## 2.2 Ceny krypto
### TO DO
Dane pobieramy z `https://api.coinmarketcap.com/data-api/v3.1/cryptocurrency/historical?id=1027&timeStart=1648771200&interval=1d&convertId=2781`.
Projekt StockHistoryImporter --> CryptoPageName --> DataImporter
var cryptoList = await new CoinListImporter().Get500CoinsList();

# 3. Podatek
- podatek od np dywidend osobno niz podatek od akcji
- podatek wyliczamy od zamknietych pozycji (zamknecia zawieraja zysk wiec otwarcia nas nie obchodzą)

# 4. Logowanie, nie potrzebne dopóki przechowywujemy dane usera lokalnie

# 5. Notatki i tier lista spółek, w przyszłości, współdzielenie? 

# 6. Uruchamianie lokalne
## 6.1 Backend (BE)
Zainstaluj .NET 9 SDK i Azure Functions Core Tools v4.
W osobnym terminalu uruchom Azurite, którego host Functions używa zgodnie z ustawieniem `AzureWebJobsStorage=UseDevelopmentStorage=true` w `AzureFunctions/local.settings.json`.
Endpointy korzystające z Azure Blob Storage nadal wymagają dostępu do skonfigurowanego konta i danych w Azure.
```powershell
npx --yes azurite --location "$env:TEMP/tradingapp-azurite-data"
```
Osobny terminal:
```
cd AzureFunctions
dotnet run --framework net9.0 -- --port 7137
```
API jest dostępne pod adresem `http://localhost:7137/api/`.
## 6.2 Frontend (FE)
Zainstaluj Node.js 22 z npm.
```
cd TradingWebApp.UI
npm ci
npm start
```
Otwórz [http://localhost:4200/](http://localhost:4200/). Frontend wysyła zapytania do lokalnego API na porcie 7137.

# Słownik
- instrument / trade instrument - firma/waluta/kryptowaluta np. Microsoft, Bitcoin, USD
- ticker - skrót dla danego instrumentu giełdowego, np NVDA dla NVIDI.
- wspierany ticker - ticker dla którego cena jest pobierana i przechowywana przez system.
- trade - pojedyncza transakcja
- current trade/position - obecnie otwarta pozycja na danym instrumencie
- long - pozycja 'normalna' czyli kupno po x i potem sprzedaz po y
- short - pozycja 'na spadki' czyli 'pożyczasz' instrument od giełdy z obowiązkiem zwrotu takiej samej ilosci, pożyczasz x akcji po Y, płacisz za nie i oddajesz później x akcji po Z

