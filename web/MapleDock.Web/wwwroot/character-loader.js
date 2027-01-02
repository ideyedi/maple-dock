// 캐릭터를 보는 데 쓰는 모듈과 모양을 받는다. 첫 화면이 커지지 않게 이 이름들도 쓸 때 받는다.

/** 서로 부르는 것까지 모두. 읽어 가며 받으면 세 번 오가므로, 이름을 적어 두고 한꺼번에 받는다. */
const MODULES = ["banner", "character", "dummies", "enhancement-history", "equipment", "expiration", "fragments", "hexa", "library", "looks", "scheduler", "skills", "symbols", "tabs", "union"];
/** 받았거나 받는 중인 character.css. */
let style;

/** 캐릭터 목록이 와야 보이는 화면의 모양을 받는다. 그 화면을 열기 전에 기다려 모양 없이 비치지 않는다. 받지 못했으면 다음에 다시 부른다. */
function loadStyle() {
    return style ??= new Promise((resolve, reject) => {
        const link = document.createElement("link");
        link.rel = "stylesheet";
        link.href = document.body.dataset.style;
        link.onload = resolve;
        link.onerror = () => {
            style = undefined;
            link.remove();
            reject();
        };
        document.head.append(link);
    });
}

/** 이 모듈을 부르면 바로 받아만 둔다. modulepreload 로 받지 못하면 load 도 요청 없이 실패하는 브라우저가 있어 fetch 로 받는다. */
const ahead = Promise.all(MODULES.map(name => fetch(new URL(`./${name}.js`, import.meta.url)).then(response => response.arrayBuffer()).catch(() => {})));
loadStyle().catch(() => {});

/** 받아 둔 것을 쓰고, 받지 못한 것은 다시 받는다. 받는 중이면 기다려 두 번 받지 않는다. */
export const load = () => Promise.all([...["character", "library", "looks"].map(name => ahead.then(() => import(`./${name}.js`))), loadStyle()]);
