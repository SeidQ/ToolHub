---
inclusion: auto
name: teams-daily-checkin
description: Teams Workflows "DAILY CHECK-IN" kartının (Debrief) cavablarını hazırlamaq və ya doldurmaq.
---

# Teams Daily Check-in kartı

Workflows bot-u hər iş günü təxminən 09:05-də (Bakı vaxtı) 1:1 chat-a "DAILY CHECK-IN" kartı göndərir. Cavablar Debrief komandasının "EUT - All" kanalına düşür.

## Kartın sahələri (Adaptive Card 1.2)

| id | Sual | Tip | Məcburi |
|---|---|---|---|
| `yesterday` | What did you complete yesterday? | mətn | bəli |
| `today` | What is your plan for today? | mətn | bəli |
| `blockers` | Any blockers / risks? | No / Yes | bəli |
| `blockers_details` | If Yes, please describe | mətn | xeyr |
| `help` | Do you need help? | No / Yes | bəli |

## Cavabların məzmunu hər gün real işdən çıxarılır

- İstifadəçinin göstərdiyi nümunə yalnız **format**dir, məzmun deyil. Mətni olduğu kimi köçürmə.
- Format: ingiliscə, qısa cümlələr, hər maddə ayrıca abzas, aralarında boş sətir, bug nömrələri yalnız vacibdirsə.
- `yesterday` = əvvəlki iş günündə həqiqətən görülən iş (TFS-də AZTelekom hesabının dəyişiklikləri, comment-lər, yaradılan bug-lar, bu söhbətlərdəki iş).
- `today` = bugünkü plan (açıq qalan bug-lar, gözləyən cavablar, davam edən tapşırıqlar).
- Mənim görmədiyim işlər ola bilər (məs. Drop 1 static analysis, Drop 2 test case-lər). Mətni təsdiq üçün göstər, istifadəçi əlavə edə bilər.
- `blockers` = **No**, `help` = **No** (istifadəçi adətən No seçir). Real blokerlər varsa soruş.

## Göndərmə

1. Kartı oxu: `scripts\node_run.cmd scripts/teams_raw_message.mjs <conversationId> 3` (xam mesaj) və `python scripts/teams_card_decode.py <raw.json> <messageId>` (sahələr).
2. Cavabları `artifacts/teams_card_answers.json` faylına yaz, mətni istifadəçiyə göstər və təsdiq al.
3. Dry-run: `scripts\node_run.cmd scripts/teams_card_submit.mjs <conversationId> <messageId> artifacts/teams_card_answers.json` (heç nə göndərmir).
4. Təsdiqdən sonra `--send` əlavə et. Submit geri qaytarılmır, cavab kanala düşür.
5. Workflows chat-ın `conversationId`-si hər istifadəçidə fərqlidir: `teams_search` ilə `from:Workflows sent:today` axtar, nəticədəki `conversationId` və `messageId` götürülür. `artifacts/` qovluğu git-ə düşmür, `answers.json`-u özün yarat.
6. Alternativ (UI): `scripts/teams_card_ui.mjs` (Teams web, `TEAMS_HEADLESS=false`, göndərmək üçün `submit` rejimi və `TEAMS_CARD_CONFIRM=send`).

## Qeydlər

- Node skriptlərini `scripts\node_run.cmd` ilə işlət: repo-dakı portativ Node-u (`vendor\node`) avtomatik seçir, yoxdursa sistem `node`-u istifadə edir.
- Teams MCP kartı yalnız "Card - access it on go.skype.com/cards.unsupported" kimi göstərir. Kartın JSON-u xam mesajda `<Swift b64="...">` içindədir.
- Submit endpoint-i: `POST /api/chatsvc/<region>/v1/agents/28:<bot>/invoke`, body `name: "messageback"`, `value` = kartın `ProtectedContent` token-i + cavablar. Token və `userAadToken` heç vaxt fayla yazılmır və ya çıxışda göstərilmir.
