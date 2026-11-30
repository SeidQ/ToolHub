# TFS defect formatı (Symptom)

Defekt yaradanda və ya redaktə edəndə (öz bug-ın da, başqasının bug-ı da) Symptom bu şablonda olur. Nümunə: #333007, #330404.

## Bölmələr (bu ardıcıllıqla, başlıqlar dəqiq belə)

1. `<b>Description / Symptom</b>`: 1-2 cümlə. Lazımdırsa bir sətir "Document reference: ...".
2. `<b>Preconditions</b>`: profil, mövcud data.
3. `<b>Test Data</b>`: URL, müştəri/abonent, email, proses/ticket nömrələri.
4. `<b>STR</b>`: `<ol><li>...</li></ol>` nömrəli siyahı.
5. `<b>Expected Result</b>`
6. `<b>Actual Result</b>`
7. `<b>Screenshots / Attachments</b>`: hər şəkil üçün qalın başlıq + `<img>`, yalnız `_marked` versiya.
8. `<b>Supporting Logs/Trace</b>`: vaxt (Bakı), endpoint (metod + URL), status, request və response, correlation ID, error mesajı.
9. `<b>Related Work</b>`: əlaqəli bug-lar, sənəd, `ENV: PROD` / `PREPROD`.

Məcburi: Description, STR, Expected Result, Actual Result. Hamısı ingiliscə.

## Mühit (env): yalnız bir

- Defektdə **bir** mühit olur. Title-da `[PREPROD][PROD]` kimi iki teq və ya sahədə iki dəyər yazma.
- PREPROD defekti PROD-da da təkrarlanırsa (tam yoxlanıb, sübut var), defekti **PROD-a çevir**: title-da `[PREPROD]` → `[PROD]`, `Microsoft.VSTS.CMMI.FoundInEnvironment` = `PROD`. PROD daha prioritetdir.
- PROD-da təkrarlanmırsa və ya yoxlana bilmirsə, defekt PREPROD olaraq qalır. "Not reproduced" comment-i yalnız istifadəçi istəsə yazılır.
- Çevirmədən sonra `validate`-də `env_status: ok` olmalıdır.

## HTML-in düzgün yazılması

- Bölmələr arasında `<br><br>`, sətirlər arasında `<br>`. Dırnaq `&quot;`.
- Şəkil: əvvəl `attachment(action="add")` ilə yüklə, sonra qaytarılan `attachment_id` ilə:
  `<img src='https://tfsservice.suntech.com.pl/tfs/DefaultCollection/a0c1a437-f1e9-4c35-bb6f-2cd5ce0ed07f/_apis/wit/attachments/<attachment_id>?fileName=<ad>.png' alt=<ad>.png>`
- Endpoint/API cavabı lazımdırsa: request və response-u Supporting Logs/Trace-ə mətn kimi yaz, əlavə olaraq marked screenshot qoy.

## Yazma qaydası (səhv format olmasın)

- `update_fields(symptom=...)` HTML-i olduğu kimi saxlayır (tag yoxdursa plain text escape olunur). Əmin deyilsənsə `extra_fields={"Microsoft.VSTS.CMMI.Symptom": "<html>"}` istifadə et.
- `append` əvəzinə bütün Symptom-u bu şablonla `replace` et ki, bölmələr qarışmasın. Bug-ın mövcud mənasını dəyişmə.
- Yazdıqdan sonra **mütləq** yoxla:
  1. `validate(item_id=..., mark_checked=False)`: `errors: 0` olmalıdır.
  2. `get_work_item(full=True)`: Symptom-da `&lt;` / `&amp;quot;` görünürsə HTML escape olunub, `extra_fields` ilə yenidən yaz.
- Comment-lər isə plain text-dir (`tfs-comment-format.md`).
