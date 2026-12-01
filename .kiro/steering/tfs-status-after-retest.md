# TFS status after retest

Bu qayda retest nəticəsinə görə bug-ın statusunu dəyişəndə tətbiq olunur.

## Fix PREPROD-da (və ya STG-də) təsdiqlənib, PROD-da hələ yoxlanmayıb

- Status **həmişə** `Pending PROD Deployment` olur. Bug-ı `Ready for Testing`, `In testing` və ya `Answered` statusunda qoyma, bağlama da.
- TFS birbaşa keçidə icazə vermir. Ardıcıllıq belədir:
  1. `Ready for Testing` → `In testing`
  2. `In testing` → `Pending PROD Deployment`
  Bug başqa statusdadırsa (məs. `Active`, `Answered`), əvvəl onu `In Progress` → `Ready for Testing` yolu ilə gətir. Nümunə: #330404 (rev 18-22).
- Bug səhvən `Done` edilibsə: `Done` → `Active` → `In Progress` → `Ready for Testing` → `In testing` → `Pending PROD Deployment`. Bu düzəlişdə **comment yazılmır**, yalnız status dəyişir. Nümunə: #330192, #330193, #330527, #332049 (30.11.2026).
- Kod dəyişikliyi olmayıbsa (not reproduced, davranış qəbul edilib), deploy lazım deyil, `Done` qalır. Nümunə: #330409, #332696.
- Retest comment-i status dəyişməzdən əvvəl yazılır: harada düzəldiyi (mühit, build, profil) və "PROD will be checked after the deployment".
- Nümunə: #332174 (30.11.2026).

## Retest-də hələ təkrarlanır

- Status `Active` olur (`Answered` / `Ready for Testing` → `Active`). Comment-də nəyin düzəlmədiyi və sübut olur.

## PROD-da da düzəlib (deploy-dan sonra)

- PROD-da yoxlanıb təsdiqlənibsə, bug bağlanır. Comment-də PROD build və yoxlama tarixi göstərilir.

## Retest başqa bug səbəbindən mümkün deyil

- Status `Blocked` olur (birbaşa keçid işləyir: `Answered` / `In testing` → `Blocked`), `Microsoft.VSTS.CMMI.Blocked` = `Yes`, bloklayan bug ilə Related link.
- Comment qısa olur: nə yoxlana bilmir, hansı bug-a görə (#ID), o düzələndən sonra yoxlanacaq.
- Nümunə: #330529, #332099 (01.12.2026), bloklayan bug #333489.
