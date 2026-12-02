# OCM kəşfiyyat nəticələri (oflayn, mərhələ 1)

Mənbə: `ocm.azercell.com:8080`-dən yüklənmiş jar-lar, sətir analizi (dekompilyasiya hələ yoxdur). OCM-ə heç bir sorğu göndərilməyib.

## Arxitektura

- Java Swing client (`OCMClient.jar`, 2817 fayl), main class `com.azercell.ocm.gui.OCMMain`. Versiya sətri `2.10.00.00`.
- Server ilə əlaqə əsasən **HTTP servlet**-lər vasitəsilə gedir. Host/path konfiqurasiyası `com.azercell.ocm.utils.CAConfigs` və `ca.CAConfigs` siniflərindədir (`ServletsHost`, `ServletsHostLazy`, `ServletsHostTest`, `ServletsBase`, `ServletPath`).
- `com/app_configuration.xml`-də JBoss EJB (JNDI `jnp://...:1099`) konfiqurasiyası da var: `SearchManagerEJB`, `GenericManagerEJB`, `InvoiceManagerEJB`, `PaymentManagerEJB`, `DeviceManagerEJB`, `TicklerManagerEJB` və s. Default `127.0.0.1`, prod `10.0.139.86` şərhdədir. Bunun hələ aktiv olub-olmadığı bilinmir (köhnə ola bilər).
- `ServiceBridgeClient.jar` müştəri datası kanalı deyil: Netty üzərində mesaj körpüsüdür (`CONNECT`, `SENDMESSAGE`, `SENDBULKMESSAGE`, `GETSUPPORTEDCONSUMERS`), daxili mətn protokolu, `bridgeUserName` / `bridgeApplicationName` ilə.

## Tapılmış əsas servlet-lər

| Servlet | Ünvan (class-da) | Ehtimal olunan rol |
|---|---|---|
| DFC | `http://191.0.0.35:8004/DFC/servlet/DFCServlet`, `DFCServletHTTP` | Əsas data servisi (OCMHome, Ticklers istifadə edir) |
| CCH2 | `http://191.0.0.35:8022/CCH2/servlet/com.azercell.cch2.server.CCH2ServletHTTP(New)` | Customer care / tickler |
| ELARC / IAS2 | `:8016/ELARC/...ELARCServlet`, `:8006/ELARC/...IAS2Servlet` | Auth / access (IAS2_UTIL.jar ilə əlaqəli) |
| Bills | `BillsServlet?id=` | Faktura (OCMInvoices) |
| FAQ | `:7000/FAQ/servlet/...` | FAQ |
| RBT | `vaskas.azercell.com:7878/RBTIntegration/services/RBT/wccAccess/` | VAS / RBT (SOAP) |
| Digər | `cpm.azercell.com`, `flex-note-ui-prod.k8s-stage.azercell.com`, `action-doc.appazercell.uat`, `e-invoices.azercell.com` | Xarici inteqrasiyalar |

`OCMHome`-da `servletURL`, `servletURLLazy`, `endpoint` sahələri var, yəni aktiv URL runtime-da `CAConfigs` / JNLP codebase-dən qurulur.

## MCP üçün nəticə

- Şəbəkə yolu realdır: client HTTP servlet-lərə sorğu göndərir. Sorğu/cavab formatını (XML ehtimalı yüksəkdir, `XMLAnswers`, `.xsl` faylları var) və login axınını bilmək üçün **dekompilyasiya** lazımdır.
- Ən vacib siniflər: `CAConfigs`, `CAConfigsClient`, `OCMHome`, `OCMMain`, `XMLAnswers`, login dialoqu, IAS2_UTIL.
- Qayda: axtarış yalnız istifadəçinin verdiyi test nömrələri ilə (`.kiro/steering/ocm-rules.md`).

## Mərhələ 2: dekompilyasiya nəticələri (CFR 0.152, `research/src/`)

### Konfiqurasiya
- `ca.CAConfigs` bütün servis ünvanlarını runtime-da `<codebase>config.jsp`-dən oxuyur (`http://ocm.azercell.com:8080/config.jsp`), `%TEMP%\config.properties`-ə yazır. Class-dakı sabit IP-lər yalnız köhnə test dəyərləridir (`initTestParams`, çağırılmır).
- Əsas servlet: `ServletsHost + "/CAServerSide/" + ServletsBase + "Rkv"` (ServletsBase adətən `ca.server.`). Test rejimi üçün `ServletsHostTest`.

### Protokol (əsas kanal)
- `OCMHome.sendRequest(Vector req, mode)`: HTTP POST, body = **Java serialized `java.util.Vector`** (`ObjectOutputStream`), cavab da Java serialized obyekt (`ObjectInputStream`).
- Vector: `[komanda, arg1, arg2, ..., timestamp(GMT+4), FDOffice, "USERNAME:MINIMAL_VERSION:memcachedKey"]`. Son 3 element avtomatik əlavə olunur.
- Xüsusi cavablar: `SESSION_INVALID`, `VERSION_INVALID`, `ENDPOINT_NOT_FOUND`, `ERROR`.
- Sessiya = `memcachedKey` (login-dən sonra `processLoginViaMemCached` ilə alınır).
- EJB/JNDI (`SearchCommunicator`, `app_configuration.xml`) köhnə qatdır, default `127.0.0.1`. Axtarış ekranı (`OCMSearch`) onu deyil, `sendRequest`-i istifadə edir.

### Login
1. `LoginFromNetwork`: Windows NT SID (`NTLoginAuth` JAAS) + username → server username qaytarır (`Wrong pass!!!` / `ERROR` = uğursuz). Yəni domain SSO.
2. Uğursuzdursa `Login`: `["Login", USERNAME, PASSWORD.toUpperCase()]` → Integer (`-1` səhv, `2` parol vaxtı keçib).
3. Sonra `processLoginViaMemCached` → `memcachedKey`, `getFDOfficeAndUsr`, `getDomainUsername`, `GetRights3`, `GetInit`.
- Parol serializasiya olunmuş obyekt içində **HTTP (TLS yox)** ilə gedir.

### Axtarış (OCMSearch)
- `SeachCustomerByGSMNum` (yazılış belədir), `SeachCustomerByParam`, `GetCustId`, `isMultiContract`, `checkPortedOut`, `CheckForFraudList`, `getCoId`, `isArchivedNumber`.
- **Hər axtarış server tərəfdə loglanır**: `WriteLogForUser` → `"Search for gsm #: <nömrə>, Reason: ..."` istifadəçi adı ilə. MCP ilə edilən sorğular da login olan istifadəçinin adına audit-ə düşəcək.

### MCP üçün texniki nəticə
- MCP server Java-da (və ya Java sidecar ilə) yazılmalıdır, çünki protokol Java serializasiyasıdır və cavab obyektləri OCM class-larıdır (`OCMClient.jar` classpath-da lazımdır).
- Ən təhlükəsiz giriş: istifadəçinin öz sessiyası (SSO / öz login-i). Parol MCP-də saxlanmır.
- Test nömrəsi allowlist-i `sendRequest` çağırılmazdan əvvəl kodda yoxlanmalıdır.

## Növbəti addımlar

1. Portativ JDK + CFR dekompilyatoru endirmək (admin hüququ lazım deyil).
2. Yuxarıdakı sinifləri dekompilyasiya edib login axınını, aktiv host-u və sorğu formatını çıxarmaq.
3. Login mərhələsi: istifadəçi özü login edir, sonra yalnız test nömrəsi ilə bir sorğu yoxlanılır.
