const addCharacter = async name => ev(`(() => { const form = document.querySelector(".add-character"); form.elements[0].value = ${JSON.stringify(name)}; form.requestSubmit(); })()`);
await load();
const S = `document.body.dataset.screen`;
const locked = `document.querySelector("#page-locked").checkVisibility()`;
const guideKey = `#page-locked [data-action=ask-key]`;
const refreshOff = `document.querySelector("#refresh").ariaDisabled === "true"`;
await shot("first-1280"); 
// 첫 방문에 주간 보스: 캐릭터도 character.css 도 없다
await click("#open-weekly-boss"); await sleep(300);
ok("캐릭터 없이도 주간 보스 안내", await ev(`${S} === "weekly-boss" && document.querySelector("#weekly-boss .guide").checkVisibility() && !document.querySelector("#weekly-boss .tool-body").checkVisibility() && !document.querySelector("#weekly-boss .weekly-fetch").checkVisibility() && document.activeElement.id === "weekly-boss-title" && !${keyDialog.isOpen}`), await ev(`${S}+document.activeElement.id`));
ok("character.css 없이", !(await ev(`[...document.styleSheets].some(x => x.href.includes("/character."))`)));
await ev("void (window.old = true)"); await cdp("Page.reload"); ok("F5 도 그 안내", await until(`!window.old && ${S} === "weekly-boss" && document.querySelector("#weekly-boss .guide").checkVisibility()`));
await click("#weekly-boss [data-action=ask-key]"); ok("안내의 버튼은 키 창", await ev(keyDialog.isOpen)); await keyDialog.close(); ok("닫으면 그 버튼", await ev(`document.activeElement === document.querySelector("#weekly-boss [data-action=ask-key]")`));
await click("#weekly-boss [data-action=ask-key]"); const n0 = await lookedUp(async () => { await keyDialog.submit(KEY); await until(`!${keyDialog.isOpen}`); await sleep(500); }); ok("키를 넣으면 주간 보스", n0 === "바로 list" && await ev(`${S} === "weekly-boss" && !document.querySelector("#weekly-boss .guide").checkVisibility() && document.querySelector("#weekly-boss .tool-body").checkVisibility()`), n0); await forget(); await sleep(200);
await click("#open-enhancement"); await sleep(200); ok("강화 통계 안내", await ev(`${S} === "enhancement" && document.querySelector("#enhancement > .guide").checkVisibility() && !document.querySelector("#enhancement .tool-body").checkVisibility()`));
await click("#enter-key"); await keyDialog.submit(KEY); await until(`!${keyDialog.isOpen}`); await sleep(500); ok("위의 버튼으로 넣어도 강화 통계", await ev(`${S} === "enhancement" && document.querySelector("#enhancement .tool-body").checkVisibility() && document.querySelector("#enhancement [data-part=fetch]").checkVisibility()`)); await forget(); await sleep(200);

await lookUp("시험1"); await until(at("overview", "시험1")); await settled();
for (const page of ["skills", "growth", "history"]) {
    const names = await lookedUp(() => click(`#tab-${page}`));
    ok(`${page} 는 부르지 않고 안내`, names === "" && await ev(`${locked} && ${refreshOff} && !${keyDialog.isOpen} && true`), `${names} ${await text("#page-locked p")}`);
    console.log("   ", await text("#page-locked p"), "| h2 focus", await ev("document.activeElement.id"));
}
ok("새로고침 단추도 부르지 않음", await lookedUp(() => click("#refresh")) === "");
await ev("history.back()"); ok("뒤로 가면 성장 안내", await until(`${locked} && document.querySelector("#tab-growth").ariaSelected === "true"`)); await ev("history.forward()"); await sleep(200);
await ev("void (window.old = true)"); await cdp("Page.reload"); const n1 = lookups.length; ok("F5 해도 기록 안내", await until(`!window.old && ${S} === "character" && ${locked} && document.querySelector("#tab-history").ariaSelected === "true"`)); await sleep(600); console.log("    F5 호출", lookups.length - n1);
await click("#tab-overview"); await settled(); ok("개요로 가면 그려짐", await until(at("overview", "시험1")));
await click("#tab-scheduler"); await settled(); console.log("    일정", (await text("#panel-scheduler .schedule-top"))?.slice(0, 160), "|", await ev(`document.querySelector("#panel-scheduler .schedule-top")?.innerText`));
await click("#tab-skills"); await click("#switcher"); await until(`${S} === "picker"`); await loaded();
ok("카드가 맨 끝", await ev(`(x => x.lastElementChild.className.startsWith("all-characters") && x.childElementCount === 2 && document.querySelector(".world-count").textContent === "1명")(document.querySelector(".cards.shown"))`));
ok("그림 채우기는 숨김", !(await ev(`document.querySelector(".fill-looks").checkVisibility()`)));
const boxes = () => ev(`JSON.stringify([...document.querySelectorAll(".cards.shown > li")].map(x => { const r = x.getBoundingClientRect(), s = x.querySelector("strong"); return [Math.round(r.left), Math.round(r.top), Math.round(r.width), Math.round(r.height), s.scrollWidth > s.clientWidth, Math.round(s.getBoundingClientRect().height)]; }))`);
for (const w of [1280, 768, 390, 360, 320]) { await size(w, 844); console.log("    카드", w, await boxes(), "넘침없음", await noScroll()); }
await size(1200, 800);
await click(".all-characters button"); ok("카드는 키 창", await ev(keyDialog.isOpen) && await ev(`${S} === "picker"`)); await keyDialog.close(); ok("닫으면 카드에 초점", await ev(`document.activeElement === document.querySelector(".all-characters button")`));
// 잠긴 탭에서 키 넣기
await click('.shown .card .pick'); await settled(); console.log("    다시 연 탭", await ev(`history.state.page`)); await click("#tab-skills"); await click(guideKey);
nexon.mode = "OPENAPI00005"; await keyDialog.submit(KEY); await until(`document.querySelector("#dialog-key-error").textContent !== ""`); ok("거절되면 창에 까닭", await ev(keyDialog.isOpen), await keyDialog.error()); nexon.mode = "ok"; await keyDialog.close(); ok("닫으면 안내 그대로", await ev(`${locked} && document.activeElement === document.querySelector("${guideKey}")`));
await click(guideKey); const n2 = await lookedUp(async () => { await keyDialog.submit(KEY); await until(at("skills", "시험1")); await settled(); }); ok("키를 넣으면 그 탭", await ev(`!${keyDialog.isOpen} && !${locked} && document.activeElement.id === "tab-skills"`), n2); console.log("    ", n2);
await click("#tab-growth"); await settled(); ok("키가 있으면 성장도 열림", await ev(`!${locked}`)); await click("#switcher"); ok("키가 있으면 카드 없음", await ev(`!document.querySelector(".all-characters").checkVisibility() && document.querySelectorAll(".shown .card").length === 25`));
// 맨 끝 카드를 숨긴 뒤 초점
await click('#worlds [data-world="엘리시움"]'); await click(".shown .card:nth-last-child(2) .hide"); ok("맨 끝을 숨기면 앞 카드에 초점", await ev(`document.activeElement.matches(".card .hide")`), await ev(`document.activeElement.className`));
await click('.shown .card .pick'); await until(`${S} === "character"`); await settled(); await click("#tab-skills"); await settled();
nexon.mode = "OPENAPI00005"; await click("#sync"); await until(keyDialog.isOpen); await sleep(300); console.log("    거절", await keyDialog.error(), await ev(S)); nexon.mode = "ok"; await keyDialog.close(); await sleep(400);
await ev("history.back()"); await sleep(800); console.log("    거절 뒤 뒤로", await ev(`JSON.stringify([${S}, history.state])`), await ev(locked));
await forget(); await sleep(200);
// 다른 계정의 캐릭터: 계정에 없는 것을 추가하고 잠긴 탭에서 키 넣기
nexon.list = characters.slice(0, 10); await lookUp("시험20"); await until(at("overview", "시험20")); await settled(); await click("#tab-skills"); await click(guideKey); const n3 = await lookedUp(async () => { await keyDialog.submit(KEY); await until(at("skills", "시험20")); await settled(); }); ok("계정에 없는 캐릭터도 스킬이 열림", await ev(`history.state.page === "skills"`), n3); console.log("    ", n3); await forget(); nexon.list = characters;
// 목록이 실패해도
await lookUp("시험1"); await until(at("overview", "시험1")); await settled(); await click("#tab-skills"); await click(guideKey); nexon.failing = "list"; await keyDialog.submit(KEY); await sleep(2500); console.log("    목록 실패", await ev(`JSON.stringify([${S}, ${keyDialog.isOpen}, document.querySelector("#tab-skills").ariaSelected, ${locked}, document.querySelector("#library-error").textContent])`)); nexon.failing = undefined; if (await ev(keyDialog.isOpen)) await keyDialog.close(); await sleep(300); await forget();
// 돌려 보지 않았던 상태
const press2 = async selector => { const { x, y } = await ev(`(r => ({ x: r.left + r.width / 2, y: r.top + r.height / 2 }))(document.querySelector(${JSON.stringify(selector)}).getBoundingClientRect())`); for (const type of ["mousePressed", "mouseReleased"]) await cdp("Input.dispatchMouseEvent", { type, x, y, button: "left", clickCount: 1 }); await sleep(100); };
await until(FIRST); await lookUp("시험1"); await until(at("overview", "시험1")); await settled();
await press2("#tab-skills"); ok("마우스로 누르면 초점은 탭에", await ev(`${locked} && document.activeElement.id === "tab-skills"`)); await press("Tab", "Tab", 9); ok("Tab 한두 번이면 안내의 버튼", await ev(`document.activeElement === document.querySelector("${guideKey}")`) || (await press("Tab", "Tab", 9), await ev(`document.activeElement === document.querySelector("${guideKey}")`)), await ev("document.activeElement.id"));
await click("#switcher"); await sleep(200); await addCharacter("시험2"); ok("처음 여는 캐릭터는 개요", await until(at("overview", "시험2"))); await settled();
await click("#switcher"); await click('.shown .card[data-name="시험1"] .pick'); await sleep(300); ok("보던 캐릭터로 돌아오면 보던 탭의 안내", await ev(`${locked} && document.querySelector("#tab-skills").ariaSelected === "true"`));
await click(guideKey); nexon.answers = { list: { wait: 800 } }; await keyDialog.submit(KEY); await sleep(150); await keyDialog.close(); await sleep(1200); nexon.answers = {}; ok("확인하는 중에 닫으면 안내 그대로", await ev(`${locked} && sessionStorage["api-key"] === undefined && document.activeElement === document.querySelector("${guideKey}")`));
// 키를 넣고 스킬, 개요, 주간 보스를 다닌 뒤 거절
await click(guideKey); await keyDialog.submit(KEY); await until(at("skills", "시험1")); await settled(); await click("#open-weekly-boss"); await sleep(400); await click("#open-listing"); await sleep(400);
nexon.mode = "OPENAPI00005"; await click("#sync"); await until(keyDialog.isOpen); nexon.mode = "ok"; await sleep(500); await keyDialog.close(); await sleep(300);
const n4 = lookups.length; await ev("history.back()"); await sleep(600); ok("거절 뒤 뒤로 가다 주간 보스에 닿으면 안내", await ev(`${S} === "weekly-boss" && document.querySelector("#weekly-boss .guide").checkVisibility()`), await behind());
await ev("history.back()"); await sleep(1200); ok("더 뒤로 가 스킬에 닿으면 안내", await ev(`${S} === "character" && ${locked} && document.querySelector("#tab-skills").ariaSelected === "true"`), await behind()); console.log("    그동안", lookups.slice(n4).map(({ path }) => path.replace(/\?.*/, "")).join());
// 지난 하루의 자리. 키 없이 오면 최신 값이다
await ev(`history.replaceState({ ...history.state, page: "overview", day: "2026-12-29" }, "")`); await ev("void (window.old = true)"); await cdp("Page.reload"); ok("지난 하루의 자리는 최신 값", await until(`!window.old && ${at("overview", "시험1")} && document.querySelector("#day-bar").hidden && history.state.day === undefined`)); await settled();
await click("#open-enhancement"); await sleep(200); await click("#open-listing"); await sleep(200); await forget(); await until(FIRST); await ev("history.back()"); await sleep(400); ok("저장한 것을 지운 뒤 뒤로 가다 강화 통계에 닿으면 안내", await ev(`${S} === "enhancement" && document.querySelector("#enhancement > .guide").checkVisibility()`), await behind());
ok("오류 없음", problems.length === 0, problems.join(" / "));
console.log(`${checks} 가운데 ${failures} 실패`); process.exit(0);
