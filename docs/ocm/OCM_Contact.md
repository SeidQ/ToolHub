# OCM – Contact screen: Functional Requirements

| Item | Value |
|---|---|
| Application | OCM – On-Line Customer Manager (Azercell internal CRM, Java Swing, client v2.10.00.00) |
| Screen | Left menu → **Contact** (`com.azercell.ocm.gui.OCMContact`) |
| Purpose | View and maintain the contact/address records of the selected customer (custcode) |
| Prepared | 02.12.2026 |
| Sources | (O) observed in PROD OCM on test number 516268014, user SGAZIYEV; (C) derived from the decompiled client code. Server-side behaviour is not visible and is marked as assumption (A). |

---

## 1. Preconditions

| ID | Requirement | Src |
|---|---|---|
| CON-PRE-01 | The user must be logged in to OCM. | O |
| CON-PRE-02 | A customer must be selected first via **Search** (e.g. by MSISDN). The selected MSISDN is shown as the root node of the left menu (e.g. `516268014`). | O |
| CON-PRE-03 | If no customer is selected (`CustomerId` empty), the screen must open with all action buttons disabled (Assign, Create/edit Contract, DeAssign, Delete, Save, New Address). | C |
| CON-PRE-04 | Opening the screen loads, in this order: contact record #1 (`GetCustomerContact`), custcode statistics (`GetCustcodeStats`), personal authorization code (`getCustomerPersonalCode`). | C |

## 2. Screen layout and fields

### 2.1 Person / company block

| ID | Field | Control | Rules | Src |
|---|---|---|---|---|
| CON-F-01 | Title | Combo box | Default `*None*`. | O |
| CON-F-02 | First name | Text | Max **40** characters. Input beyond 40 is blocked; on focus loss the value is cut to 40. **F3** clears the field. | C |
| CON-F-03 | Last name | Text | Max **40** characters, same behaviour as First name. | C |
| CON-F-04 | Name (patronymic / company name continuation) | Text | Max **40** characters, same behaviour as First name. | C |
| CON-F-05 | Country | Combo box | Example: `AZERBAIJAN`. | O |
| CON-F-06 | City | Editable combo box | Example: `Bakı`. | O |
| CON-F-07 | Street | Text | Max **70** characters. | C |
| CON-F-08 | Address 1 | Text | Max **40** characters. | C |
| CON-F-09 | Address 2 | Text | Max **40** characters. | C |
| CON-F-10 | Zip (for prepaid with document serial the label becomes **Doc. #**) | Editable combo box | Max **20** characters. | O, C |

### 2.2 Communication block

| ID | Field | Control | Rules | Src |
|---|---|---|---|---|
| CON-F-11 | Phone 1 | Code (max 10) + number (max 25) | F3 clears. | O, C |
| CON-F-12 | Phone 2 | Code (max 10) + number (max 25) | | C |
| CON-F-13 | Fax | Code (max 10) + number (max 25) | | C |
| CON-F-14 | E-mail | Text | Max **40** characters. Saved trimmed and in **lower case**. If not empty it must be a valid address, otherwise saving stops with the message **"Email adress is not valid!"** (text as in the app). | C |

### 2.3 Address type and navigation

| ID | Element | Behaviour | Src |
|---|---|---|---|
| CON-F-15 | **Bill** checkbox | Marks the address as billing address (`X` / blank). | O, C |
| CON-F-16 | **Private** checkbox | Marks the address as private (`X` / blank). | O, C |
| CON-F-17 | **Print Call Details** checkbox | Enabled only with right `DEVICESADDITIONALSERVICES_CHECKBOX_ITEMBILL`. Changes the contract item-bill status (`ChangeContractStatus`). | C |
| CON-F-18 | **Save** (next to Print Call Details) | Saves the item-bill / address type settings. | O |
| CON-F-19 | Address counter | Label `Address No: <current>   Total: <total>`. Updated after Previous / Next / Save. | O, C |
| CON-F-20 | **Previous** / **Next** | Load the previous / next contact record of the same customer. | O, C |
| CON-F-21 | **New Address** | Enabled only with right `CONTACT_BUTTON_NEWADDRESS`. Clears Street, Address 1, Address 2, Phone 1/2, Fax and E-mail and starts a new address record. | C |

### 2.4 Passport / contract block

| ID | Element | Behaviour | Src |
|---|---|---|---|
| CON-F-22 | Passport pin + **Get** | Read-only field. **Get** loads the contact by passport PIN (`GetCustomerContactByPassportPin`). | O, C |
| CON-F-23 | Passport pin validation | For prepaid customers with document serial **AZE N**, the PIN must be exactly **7** characters; otherwise the field border turns red and the message **"Passport pin field size must be 7 characters.."** is shown, and nothing is saved. | C |
| CON-F-24 | **Get passport data** | Fetches passport data from the external source and fills the form. | O, C |
| CON-F-25 | **Create/edit Contract** | Enabled only with right `CONTRACT_BUTTON_CreateEditContract`. Opens the contract dialog. | C |
| CON-F-26 | **Contract received** checkbox | Enabled only with right `CONTACT_CHECKBOX_CONTRRECIEV`. When checked, Save also sends `combo04 = Received`. | C |
| CON-F-27 | Custcode statistics | Read-only text: `Active`, `Deactive`, `Suspended`, `Usage`. Usage = (1 − (Suspended + Deactive) / Active) × 100, rounded down to 2 decimals. | O, C |
| CON-F-28 | Personal authorization code (PAC) message | Red text at the bottom: **"Customer doesn't have personal authorization code"** when empty, otherwise **"Customer does have personal authorization code: <code>"**. | O, C |

### 2.5 Main Save / Delete (controlled save)

| ID | Requirement | Src |
|---|---|---|
| CON-S-01 | Main **Save** and **Delete** are disabled by default. | O |
| CON-S-02 | Checking **Access to Save** shows a confirmation dialog "Warning!!!" (EN + AZ text) stating that the user confirms the data belongs to the same person, **no notification is sent to MHM**, and the user bears legal responsibility. | C |
| CON-S-03 | If the user confirms, main **Save** becomes enabled only if the user has right `CONTACT_BUTTON_SAVE`. If the user cancels, the checkbox is unchecked again. Unchecking disables Save. | C |
| CON-S-04 | On Save the checkbox is cleared, Save is disabled, and a user log entry is written: *"Checkbox Access to button Save in contact panel checked. Save without MHM!!!"*. | C |
| CON-S-05 | Save sends `SaveCustomerContact` only when at least one value has changed compared with the loaded record. | C |
| CON-S-06 | Azerbaijani characters in names and address fields are converted to the BSCS encoding before sending, and back when loading. | C |
| CON-S-07 | Success: the server message is shown in the status line, the record is reloaded, the counter is updated. For prepaid customers the resold assignment is executed (`AssignResold`). | C |
| CON-S-08 | Error: the status line shows `<server error> when saving Customer info`, or `Error Save Customer info!` on a connection error. | C |
| CON-S-09 | **Delete** is enabled only with right `CONTACT_BUTTON_DELETE` and deletes the current contact record (`DeleteCustomerContact`). | C |
| CON-S-10 | (Prepaid only) right-click on main Save opens form 34 (new user) with first name, last name, patronymic and document number prefilled. | C |

### 2.6 Company assignment (rights dependent)

| ID | Requirement | Src |
|---|---|---|
| CON-A-01 | **Assign** is enabled only with right `CONTACT_BUTTON_ASSIGN` and only when the customer has no assigned company. | C |
| CON-A-02 | **DeAssign** is enabled only with right `CONTACT_BUTTON_DEASSIGN`. | C |
| CON-A-03 | When a company is assigned, the label shows `Company: <name>`. | C |

## 3. Observed data – test number 516268014 (PROD, 02.12.2026 10:55)

| Field | Value |
|---|---|
| Custcode | 5.90108.00.00.100011 |
| Title | \*None\* |
| First name | (empty) |
| Last name | "AZERCELL TELEKOM" MƏHDUD MƏSULİYYƏ |
| Name | TLİ CƏMİYYƏTİ |
| Country / City | AZERBAIJAN / Bakı |
| Street | Shen Tepecikler |
| Address 1 / Address 2 | (empty) |
| Zip | AZC1122 |
| Phone 1 | 50 / 502310403 |
| Phone 2 / Fax / E-mail | (empty) |
| Address type | Bill ☑, Private ☑, Print Call Details ☐ |
| Address No / Total | 1 / 1 |
| Passport pin | (empty) |
| Custcode statistics | Active: 2, Deactive: 0, Suspended: 0, Usage: 100.0% |
| PAC message | Customer doesn't have personal authorization code |
| Button states | Get, Create/edit Contract, Previous, Next, Get passport data, New Address, Save (address type): enabled. Main Save, Delete: disabled. |

Pop-up during the preceding search: **"Attention!!!"** – *Holding: has vpn 1079670. Subscriber has: B2B campaign - 4G WTTX credit. Takeover is forbidden within 11 billcycles.*

## 4. Observations to confirm (not yet raised as defects)

| ID | Observation | Expected (to confirm with BA) |
|---|---|---|
| OBS-01 | The company name is split across **Last name** and **Name** in the middle of a word: `...MƏSULİYYƏ` + `TLİ CƏMİYYƏTİ`. In Search results it shows as `MƏSULİYYƏ TLİ` with a space inside the word. Likely caused by the 40-character field limit. | Long company names should be split on word boundaries, or the full name should be shown without a broken word. |
| OBS-02 | Phone 1 code is `50` and the number is `502310403`, so the operator code seems to be repeated (`50` + `50...`). | Clarify whether the number field should contain the code. |
| OBS-03 | The e-mail error message has a typo: "Email **adress** is not valid!". | "Email address is not valid!" |

## 5. Test scenarios (proposed)

| TC | Scenario | Expected result |
|---|---|---|
| TC-CON-01 | Open Contact without selecting a customer. | All action buttons are disabled. |
| TC-CON-02 | Search 516268014, open Contact. | Data as in section 3; counter `1 / 1`; PAC message shown. |
| TC-CON-03 | Previous / Next with only one address. | Record and counter stay `1 / 1`, no error. |
| TC-CON-04 | Type more than 40 characters in First name, Last name, Name, Address 1/2, E-mail; more than 70 in Street. | Input stops at the limit; on focus loss the value is cut to the limit. |
| TC-CON-05 | Press F3 in a text field. | Field is cleared. |
| TC-CON-06 | Check **Access to Save** and press Cancel in the warning. | Checkbox unchecked, Save stays disabled. |
| TC-CON-07 | Check **Access to Save** and confirm (user with `CONTACT_BUTTON_SAVE`). | Save enabled. |
| TC-CON-08 | Same as TC-CON-07 for a user without `CONTACT_BUTTON_SAVE`. | Save stays disabled. |
| TC-CON-09 | Enter an invalid e-mail (e.g. `test@`) and Save. | Message "Email adress is not valid!", nothing saved. |
| TC-CON-10 | Enter a valid e-mail in upper case and Save. | Saved in lower case. |
| TC-CON-11 | Save without changing any value. | No save request is sent; no change in data. |
| TC-CON-12 | Prepaid customer, serial AZE N, PIN with 6 characters, Save. | Red border, message about 7 characters, nothing saved. |
| TC-CON-13 | New Address, fill fields, Save. | Total increases by 1, new record shown. |
| TC-CON-14 | Check that Save writes the "Save without MHM" user log entry. | Entry present in the user log. |
| TC-CON-15 | Rights: users with and without Assign / DeAssign / Delete / New Address / Create/edit Contract rights. | Buttons enabled only for users with the right. |

TC-CON-07 to TC-CON-14 change customer data. Run them only on agreed test numbers and in an agreed environment.
