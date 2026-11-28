# Vallation Fix

Plugin serwerowy dla Space Engineers 2 4.0.0.3169 z Y51 SE2 Online 0.18.5 w trybie headless. Obsługuje cel „Dostań się do Vallation Station” w scenariuszu survival.

Jeśli kontrakt lotu jest aktywny i gra nie zaliczyła dotarcia do stacji, otwórz terminal kontraktów na Vallation Station. Serwer sprawdzi, czy postać jest przy terminalu, a następnie przekaże kontrakt do odbioru nagrody. Przy odświeżeniu listy celów serwer ukryje stary cel graczowi, którego stan kontraktów potwierdza dotarcie. Postęp podlega ustawieniom udostępniania kontraktów w Y51.

## Instalacja

W szablonie AMP od v6 otwórz **Configuration → Space Engineers 2 → Dodatki → Mody Steam i pluginy GitHub**. Kliknij **+**, wklej `https://github.com/vileider/se2-vallation-fix` i zapisz. Gdy gra jest zatrzymana, kliknij **Status → Update**, a po zakończeniu **Start**. Szablon odczyta `se2-addon.json` i sprawdzi sumę SHA-256 biblioteki. Zwykły restart zachowuje zainstalowaną wersję. Gracze korzystają z dotychczasowego klienta Y51. [Szablon AMP](https://github.com/vileider/se2-ubuntu-amp)

### Instalacja ręczna

1. Skopiuj `VallationFix.dll` do katalogu `Plugin` instancji SE2.
2. Dopisz ścieżkę do DLL w istniejącym argumencie `-plugins:` launchera, po średniku. Zachowaj wpis Y51 i pozostałe pluginy. W AMP argument może mieć taką postać.

   ```text
   -plugins:/AMP/SpaceEngineers2/Plugin/Y51_SE2Online.dll;/AMP/SpaceEngineers2/Plugin/VallationFix.dll
   ```

3. Uruchom instancję z `-y51headless`. W konsoli powinien pojawić się wpis `[Vallation Fix] Ready: Vallation terminal and player HUD.` Gracze korzystają z dotychczasowego klienta Y51.

## Test w grze

Na kopii świata wejdź postacią do Vallation Station z aktywnym kontraktem lotu i otwórz terminal. Sprawdź, czy nagroda jest do odbioru i czy cel znika po odświeżeniu HUD lub ponownym wejściu na serwer. Przy osobnych kontraktach sprawdź z drugiego konta, czy jego aktywny kontrakt jest dalej dostępny. Lokalny test potwierdził kompilację, załadowanie DLL przez `-plugins:` i instalację obu poprawek Harmony. Próba z graczem na serwerze pozostaje do wykonania.

## Kompilacja

Użyj .NET 10 SDK, bibliotek gry 4.0.0.3169 i pliku `0Harmony.dll` z Y51 SE2 Online.

```sh
dotnet build VallationFix.csproj -c Release -p:SE2Bin=/path/to/Game2 -p:HarmonyPath=/path/to/0Harmony.dll
```
