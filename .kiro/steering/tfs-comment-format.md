# TFS comment formatı

1. Hər TFS comment-i (`comment` aləti, `add` və `update`) birinci sətirdə `[Ad Soyad]` teqi ilə başlayır.
2. `Ad Soyad` portalda login olunmuş istifadəçinin adıdır. Mənbə: portal header-dəki "Log out <Ad.Soyad> (...)" mətni, məs. `Said.Gaziyev` → `[Said Gaziyev]`. Login olunmayıbsa `TFS_AUTHOR_NAME` və ya istifadəçidən soruş. Adı başqa istifadəçinin adı ilə əvəz etmə.
3. Avtomatik prefiks işləmir, ona görə teqi mətnə özün yaz. `update` ilə düzəldəndə də teq qalmalıdır. Comment-ə yazdıqdan sonra `list` ilə yoxla ki, teq təkrarlanmayıb.
4. Mətn **plain text** olsun: qalın üçün `**bold**`, sətir keçidi üçün `\n`. `<b>`, `<br>`, `<div>` kimi HTML tag-ləri yazma, tool onları mətn kimi göstərir.
5. Comment ingiliscə yazılır. Screenshot yalnız `_marked` versiya olur.
