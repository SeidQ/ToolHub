"""Decode the Adaptive Card from a raw Teams card message (see teams_raw_message.mjs).

The card JSON is base64 inside <Swift b64="..."> of the message content.
Usage: python scripts/teams_card_decode.py <raw_messages.json> [message_id] [out_card.json]
Prints a short summary (inputs, choices, actions); the full card (incl. the signed
ProtectedContent token needed to submit) is written to out_card.json only.
"""
import base64, json, re, sys

raw_path = sys.argv[1]
msg_id = sys.argv[2] if len(sys.argv) > 2 else None
out_path = sys.argv[3] if len(sys.argv) > 3 else None

msgs = json.load(open(raw_path, encoding="utf8"))
msg = next((m for m in msgs if not msg_id or m["id"] == msg_id), None)
if not msg:
    sys.exit("message not found")
m = re.search(r'<Swift b64="([^"]+)"', msg["content"])
if not m:
    sys.exit("no <Swift b64> in message")
swift = json.loads(base64.b64decode(m.group(1)).decode("utf8"))
card = swift["attachments"][0]["content"]
if out_path:
    json.dump({"message_id": msg["id"], "conversationId": msg.get("conversationId"), "swift": swift},
              open(out_path, "w", encoding="utf8"), ensure_ascii=False, indent=2)

print("message", msg["id"], msg["originalarrivaltime"], "| type", swift.get("type"), "| recipient", swift.get("recipient", {}).get("name"))
print("card version", card.get("version"), "| body items", len(card.get("body", [])))


def walk(items, depth=0):
    for it in items:
        t = it.get("type")
        pad = "  " * depth
        if t == "TextBlock":
            print(f"{pad}TextBlock: {it.get('text')!r}")
        elif t and t.startswith("Input."):
            ch = [c.get("value") for c in it.get("choices", [])]
            print(f"{pad}{t} id={it.get('id')!r} label={it.get('label')!r} required={it.get('isRequired', False)} multiline={it.get('isMultiline', False)} choices={ch} style={it.get('style')}")
        elif t == "Container":
            print(f"{pad}Container")
            walk(it.get("items", []), depth + 1)
        else:
            print(f"{pad}{t}")


walk(card.get("body", []))
for a in card.get("actions", []):
    data = a.get("data", {})
    shown = {k: (f"<{len(v)} chars>" if isinstance(v, str) and len(v) > 60 else v) for k, v in data.items()}
    print("action", a.get("type"), "id=", a.get("id"), "title=", a.get("title"), "data=", shown)
print("channelData/workflow:", json.dumps(swift.get("channelData", {}).get("workflow", {}))[:200])
