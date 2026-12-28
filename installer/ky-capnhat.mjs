// Ký bản cập nhật Quản lý tài sản (chạy trên GitHub Actions, Node 20). Cùng cách ký với Digital Shop:
// sig = Ed25519( "adm|version|sha256|url" ). Khóa ký lấy từ biến môi trường UPDATE_SIGN_KEY (base64 32 hoặc 64 byte), không in ra log.
// Dùng: node installer/ky-capnhat.mjs <file.exe> <version> <url> <notes> <pub_mong_doi> <out.json>
import { createHash, createPrivateKey, createPublicKey, sign } from "node:crypto";
import { readFileSync, writeFileSync, statSync } from "node:fs";

const [exe, version, url, notes, wantPub, out] = process.argv.slice(2);
const die = (m) => { console.error("LỖI: " + m); process.exit(1); };
if (!exe || !/^\d+\.\d+\.\d+$/.test(version || "") || !String(url).startsWith("https://") || !out) die("thiếu tham số");
const raw = Buffer.from(String(process.env.UPDATE_SIGN_KEY || "").trim(), "base64");
if (raw.length !== 32 && raw.length !== 64) die("UPDATE_SIGN_KEY không đúng định dạng (base64 32 hoặc 64 byte)");
const der = Buffer.concat([Buffer.from("302e020100300506032b657004220420", "hex"), raw.subarray(0, 32)]);
const key = createPrivateKey({ key: der, format: "der", type: "pkcs8" });
const pub = createPublicKey(key).export({ format: "der", type: "spki" }).subarray(-32).toString("base64");
if (wantPub && pub !== wantPub) die("Khóa ký không khớp khóa công khai trong phần mềm (" + pub + "); khách sẽ không cập nhật được");
const sha = createHash("sha256").update(readFileSync(exe)).digest("hex");
const size = statSync(exe).size;
const sig = sign(null, Buffer.from(`adm|${version}|${sha}|${url}`, "utf8"), key).toString("base64");
writeFileSync(out, JSON.stringify({ product: "adm", version, url, sha256: sha, size, notes: notes || "", sig }, null, 2));
console.log(`Đã ký ${version} sha256 ${sha.slice(0, 12)}… ${size} byte; khóa công khai ${pub}`);
