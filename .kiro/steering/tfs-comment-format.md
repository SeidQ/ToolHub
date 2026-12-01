# TFS comment formatı

1. Hər TFS comment-i (`comment` aləti, `add` və `update`; `update_status` comment-i də) birinci sətirdə **qalın** `[Ad Soyad]` teqi ilə başlayır: `**[Ad Soyad]**`. Teqi heç vaxt adi mətn kimi yazma.
2. `Ad Soyad` portalda login olunmuş istifadəçinin adıdır. Mənbə: portal header-dəki "Log out <Ad.Soyad> (...)" mətni, məs. `Ad.Soyad` → `[Ad Soyad]`. Login olunmayıbsa `TFS_AUTHOR_NAME` və ya istifadəçidən soruş. Adı başqa istifadəçinin adı ilə əvəz etmə.
3. Avtomatik prefiks işləmir, ona görə teqi mətnə özün yaz. `update` ilə düzəldəndə də teq qalmalıdır. Comment-ə yazdıqdan sonra `list` ilə yoxla ki, teq təkrarlanmayıb və `<b>[Ad Soyad]</b>` kimi qalın görünür.
4. Mətn **plain text** olsun: qalın üçün `**bold**`, sətir keçidi üçün `\n`. `<b>`, `<br>`, `<div>` kimi HTML tag-ləri yazma, tool onları mətn kimi göstərir.
5. Comment ingiliscə yazılır. Screenshot yalnız `_marked` versiya olur.
