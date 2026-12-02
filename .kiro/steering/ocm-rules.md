# OCM qaydaları

OCM (Online Customer Manager) Azercell-in daxili CRM alətidir. Call center-lər istifadə edir. AZTelekom ilə əlaqəsi yoxdur. Ericsson ilə BSS transformation başlayır.

## Əsas qayda (məcburi)

- OCM-də **istənilən nömrəni axtarmaq olmaz**. Yalnız istifadəçinin açıq verdiyi **test nömrələri** axtarıla bilər.
- İstifadəçi nömrə verməyibsə, özün nömrə seçmə və axtarma.
- Bu qayda UI avtomatlaşdırmaya, birbaşa şəbəkə sorğusuna və MCP alətinə eyni dərəcədə aiddir.
- MCP alətində axtarış yalnız icazəli test nömrələri siyahısından qəbul edilməlidir. Siyahıdan kənar nömrə kod səviyyəsində rədd edilir.
- Canlı müştəri məlumatı oxunmur, yazılmır, loglanmır.

## Texniki fakt

- Java Web Start tətbiqidir (`ocm/OCM.jnlp`), main class `com.azercell.ocm.gui.OCMMain`.
- Server: `http://ocm.azercell.com:8080/`. Test: `ocmtest.azercell.com:2926` (jnlp-də şərhdə).
- Client-server əlaqəsi: HTTP POST `.../CAServerSide/ca.server.Rkv`, body Java serialized `Vector` (bax `docs/ocm/FINDINGS.md`). `ServiceBridgeClient.jar` yalnız mesaj körpüsüdür.
- MCP server `src/ocm_mcp_server.py`, OCM-in içində işləyən agent `ocm/agent/`. Giriş məlumatları və test nömrələri `src/secrets.env`-dədir (`OCM_*`).
- Dekompilyasiya olunmuş OCM kodu git-ə əlavə edilmir.

## Alətlərin istifadəsi

- Ardıcıllıq: `ocm_status` → lazımdırsa `ocm_launch` → `ocm_login` → `ocm_search(number)` → `ocm_open(section)` / `ocm_form()`.
- Pop-up-ları həmişə istifadəçiyə göstər (`popups`, `open_popups`). Error pop-up-ı mütləq qeyd et.
- Data dəyişən düymələr (`guarded`) üçün `confirm=true` yalnız istifadəçi açıq icazə verəndə.
- Defekt üçün sübut: `ocm_screenshot(mark_labels=..., mark_texts=...)` → `_marked` şəkil, `ocm_trace` → Supporting Logs/Trace.
