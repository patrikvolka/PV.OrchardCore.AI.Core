# AI Core – příručka pro administrátora

[English](GUIDE.md) · **Čeština**

Modul **AI Core** je společné místo, kde web připojíte ke službám umělé inteligence (OpenAI, Anthropic, Google nebo vlastní lokální server) a určíte, které modely smějí ostatní moduly používat. Sám žádný obsah nevytváří.

Technické podrobnosti pro vývojáře jsou v [README.cs.md](README.cs.md).

---

## 1. Než začnete

Potřebujete:

- roli **Administrator**, nebo oprávnění podle kapitoly 7,
- API klíč od poskytovatele, nebo adresu lokálního serveru (Ollama, LM Studio, LiteLLM a podobně),
- zapnutou funkci **AI Core** v **Nástroje → Funkce**.

> Poskytovatelé účtují používání podle množství zpracovaného textu. Nastavte si u nich měsíční limit útraty.

## 2. Přidání připojení

1. Otevřete **Nastavení → Umělá inteligence → Připojení**.
2. Klikněte na **Přidat připojení** a vyplňte formulář.
3. Klikněte na **Uložit**. Otevře se stránka s modely (kapitola 3).

| Pole | Co zadat |
|---|---|
| **Technický název** | Krátké označení z malých písmen, číslic, „-“ a „_“, například `openai`. Později ho nejde změnit. |
| **Zobrazovaný název** | Název, který uvidíte v administraci. Je povinný. |
| **Poskytovatel** | **Anthropic (Claude)**, **Google (Gemini)**, nebo **OpenAI-kompatibilní API** pro OpenAI a většinu lokálních serverů. |
| **URL endpointu** | U Anthropicu a Googlu nechte prázdné. U ostatních zadejte adresu, například `https://api.openai.com/v1` nebo `http://localhost:11434/v1` pro Ollamu. |
| **Přihlášení** | **API klíč / token** pro většinu služeb, **Žádné** pro lokální server bez hesla, **Hodnota ve vlastní hlavičce**, pokud to služba vyžaduje. |
| **Název hlavičky** | Jen pro přihlášení vlastní hlavičkou, například `api-key`. |
| **Klíč / token** | Klíč od poskytovatele. Ukládá se zašifrovaně a po uložení se už nezobrazí. |
| **Časový limit (sekundy)** | Jak dlouho čekat na odpověď, 5 až 600 sekund, výchozí je 120. Pomalému lokálnímu modelu dejte více. |
| **Připojení zapnuto** | Modely vypnutého připojení se nikde nenabízejí. |

> Na zadanou adresu web posílá data, se kterými moduly pracují, například zprávy z chatu nebo záznamy logu. Používejte jen služby, kterým důvěřujete.

## 3. Povolení modelů

Po přidání připojení zatím žádný model povolený není. Seznam otevřete tlačítkem **Modely** u připojení.

1. Zelený rámeček **Připojení funguje** potvrzuje, že adresa a klíč jsou v pořádku.
2. U modelů, které chcete používat, zaškrtněte **Povolen**.
3. Zkontrolujte **Typ** a zaškrtněte **Schopnosti**, které model opravdu má. Najdete je v dokumentaci poskytovatele.
4. Klikněte na **Uložit**.

| Typ | K čemu slouží |
|---|---|
| **Chat** | Odpovědi a psaní textu |
| **Embeddingy** | Vyhledávání podle významu, například v podkladech chatbota. Anthropic je nenabízí. |
| **Generování obrázků** | Tvorba obrázků. Anthropic ho nenabízí. |

| Schopnost | Význam |
|---|---|
| **Nástroje** | Model umí volat funkce webu |
| **Obrázky** | Model rozumí obrázkům na vstupu |
| **JSON** | Model umí vracet strukturovaná data |
| **Dávky** | Hromadné zpracování, obvykle za poloviční cenu a s výsledkem do 24 hodin |

Když model v seznamu není, zadejte jeho přesné označení do části **Přidat model ručně** a uložte. Schopnosti mu potom zaškrtněte v tabulce a uložte znovu.

## 4. Výběr modelu v ostatních modulech

Model se vybírá v nastavení každého modulu zvlášť. Nabízejí se jen povolené modely vhodného typu se schopnostmi, které modul potřebuje.

## 5. Ověření a dávky

**Nastavení → Umělá inteligence → Test** slouží k rychlé kontrole:

- **Chat:** vyberte model, napište prompt a klikněte na **Odeslat**.
- **Embedding:** vyberte model, zadejte text a klikněte na **Vytvořit**.
- **Chatová dávka** a **Embeddingová dávka:** odešlou malou zkušební dávku.

Testy volají skutečnou službu, takže se účtují jako běžné použití.

**Nastavení → Umělá inteligence → Dávky** ukazuje hromadné úlohy, které moduly odeslaly. Stav se kontroluje každých 5 minut a dokončené dávky zůstávají v přehledu 30 dní. Rozpracovanou dávku ukončíte tlačítkem **Zrušit**. Výsledky už hotových požadavků se ještě doručí.

### Spotřeba

**Nastavení → Umělá inteligence → Spotřeba** ukazuje, kolik tokenů moduly použily za posledních 7, 30, 90 nebo 365 dní, případně za **Vlastní období**. Token je jednotka, podle které poskytovatelé účtují, zhruba část slova.

Přehled zúžíte výběrem modulu, modelu, připojení, typu nebo zpracování a tlačítkem **Zobrazit**. Filtr platí pro čísla, grafy, tabulky i export. **Zrušit filtr** zobrazí znovu vše.

- **Tokeny po dnech** je graf spotřeby v čase. **Rozdělit graf podle** ho obarví podle modulu, modelu, nebo na vstup a výstup. Po najetí na sloupec uvidíte přesná čísla.
- **Srovnání modulů** a **Srovnání modelů** řadí největší spotřebitele.
- **Exportovat CSV** stáhne denní součty podle právě zvoleného filtru. Soubor otevřete v Excelu.
- **Podle modulů** vypisuje každý modul a modely, které použil. Zkoušky ze stránky **Test** najdete pod modulem **AI Core**.
- **Po dnech** ukazuje průběh v čase. Období delší než 92 dní se vypisuje po měsících.
- Štítek **Dávka** označuje hromadné zpracování, které bývá levnější.
- **Bez údaje** je počet požadavků, u kterých poskytovatel tokeny neuvedl. Skutečná spotřeba je pak vyšší.

Počítá se až od instalace této verze, dřívější použití v přehledu není. Stránka neukazuje ceny, pro platbu je rozhodující vyúčtování poskytovatele.

## 6. Běžné úlohy

- **Výměna klíče:** u připojení klikněte na **Upravit**, zadejte nový klíč a uložte. Prázdné pole znamená, že zůstane původní klíč.
- **Dočasné vypnutí modelu:** zrušte zaškrtnutí **Povolen**. Po opětovném povolení ho moduly znovu dostanou.
- **Trvalé odebrání modelu:** zaškrtněte **Odebrat**. Moduly, které ho používaly, o něj přijdou a musíte v nich vybrat jiný.
- **Vypnutí celé služby:** v úpravě připojení zrušte zaškrtnutí **Připojení zapnuto**.
- **Smazání připojení:** tlačítko **Smazat** odebere i všechny jeho modely.

## 7. Oprávnění

Role **Administrator** má přístup automaticky. Jiné roli ho přidělíte v **Řízení přístupu → Role** oprávněním **Manage AI connections and models**. Dávejte ho jen důvěryhodným správcům, protože určuje, kam web posílá data.

## 8. Řešení problémů

| Problém | Řešení |
|---|---|
| **Test připojení selhal** | Zkontrolujte adresu a klíč. U lokálního serveru ověřte, že běží a že se k němu dostane server webu, ne jen váš počítač. |
| Štítek **Chybí klíč** | Klíč nejde přečíst, typicky po přesunu webu na jiný server. Zadejte ho znovu v úpravě připojení. |
| **Tento poskytovatel vyžaduje API klíč** | U Anthropicu a Googlu nejde zvolit přihlášení **Žádné**. Vyberte **API klíč / token**. |
| Modul hlásí **Není povolen žádný vhodný AI model** | Povolte model správného typu a zaškrtněte schopnosti, které modul potřebuje. |
| Modul hlásí **Vybraný AI model už není povolený** | Model znovu povolte, nebo v modulu vyberte jiný. |
| Štítek **Nenabízen** u modelu | Poskytovatel model už nemá v nabídce. Vyberte v modulech náhradu. |
| Modul chybí v přehledu **Spotřeba** | Ve zvoleném období AI nepoužil, nebo ji nevolá přes AI Core. |
| Odpověď skončí vypršením času | Zvyšte **Časový limit (sekundy)**, nebo použijte rychlejší model. |
| Schopnost **Dávky** je zapnutá, ale odeslání dávky selže | Služba hromadné zpracování nepodporuje, což je u lokálních serverů běžné. Schopnost vypněte. |
| Dávka má stav **Čeká na modul** | Modul, který ji odeslal, je vypnutý. Po jeho zapnutí se výsledky zpracují. |
