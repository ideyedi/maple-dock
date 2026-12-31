// 게시한 웹의 파일을 앞단이 바로 줄 모양으로 dist 에 모은다.
// 쓰는 법: node files.mjs <dotnet publish 한 폴더> <그 웹이 떠 있는 주소>
import { cpSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";

const [published, address] = process.argv.slice(2);
const DIST = fileURLToPath(new URL("dist/", import.meta.url));
/** Cloudflare 가 읽는 _headers 의 한도. 넘는 줄은 버려진다. */
const MAX_RULES = 100;

const home = await fetch(address);
const html = await home.text();
const folder = html.match(/m\/[0-9a-f]+\//)?.[0];
if (!home.ok || !folder) throw new Error(`${address} 의 첫 화면을 읽지 못했습니다.`);

const { Endpoints } = JSON.parse(readFileSync(join(published, "MapleDock.Web.staticwebassets.endpoints.json"), "utf8"));
const valueOf = (list, name) => list.find(item => item.Name === name)?.Value;
// 압축은 Cloudflare 가 한다.
const files = Endpoints.filter(({ Selectors, ResponseHeaders }) => Selectors.length === 0 && !valueOf(ResponseHeaders, "Content-Encoding"));

// 게시한 것과 떠 있는 것이 다르면 첫 화면이 부르는 파일이 여기에 없다.
const missing = [...html.matchAll(/(?:src|href)="([^"/:]+(?:\/[^":]+)*\.\w+)"/g)].map(([, name]) => name)
    .filter(name => !name.startsWith(folder) && !files.some(({ Route }) => Route === name));
if (missing.length > 0) throw new Error(`떠 있는 웹과 게시한 폴더가 다릅니다: ${missing.join(", ")}`);

rmSync(DIST, { recursive: true, force: true });
const copy = (from, to) => cpSync(join(published, "wwwroot", from), join(DIST, to));
for (const { AssetFile, Route } of files) copy(AssetFile, Route);
// 모듈은 서버가 만든 이름의 폴더에서도 부른다(ModuleFolder.cs).
for (const { AssetFile, Route } of files) if (Route === AssetFile && /^[^/]+\.js$/.test(Route)) copy(AssetFile, folder + Route);

const security = ["Content-Security-Policy", "Referrer-Policy", "X-Content-Type-Options"].map(name => {
    const value = home.headers.get(name);
    if (!value) throw new Error(`첫 화면에 ${name} 이 없습니다.`);
    return `  ${name}: ${value}`;
});
// 나머지는 Cloudflare 의 기본값대로 쓸 때마다 바뀌었는지 묻는다.
const LASTING = "max-age=31536000, immutable";
const lasting = [`${folder}*`, ...files.filter(({ ResponseHeaders }) => valueOf(ResponseHeaders, "Cache-Control") === LASTING).map(({ Route }) => Route)];
if (lasting.length + 1 > MAX_RULES) throw new Error(`_headers 의 규칙이 ${lasting.length + 1}개로 ${MAX_RULES}개를 넘습니다.`);
writeFileSync(join(DIST, "_headers"), ["/*", ...security, ...lasting.flatMap(route => [`/${route}`, `  Cache-Control: ${LASTING}`]), ""].join("\n"));
console.log(`파일 ${files.length}개, 규칙 ${lasting.length + 1}개, 모듈 폴더 ${folder}`);
