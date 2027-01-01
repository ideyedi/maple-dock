// 배너에서 글자, 직업 일러스트, 내 캐릭터의 자리. 구도와 수는 데스크톱의 BannerLayout.cs 와 같다.
// 글자는 아무것도 가리지 않고, 내 캐릭터는 일러스트 앞에 서되 얼굴은 가리지 않는다.
// 자리가 모자라면 일러스트를 오른쪽 밖으로 밀고, 그다음 줄이고, 그래도 일러스트의 얼굴이 잘리면 위아래로 나눈다.
// 그때 내 캐릭터는 글자 위에 작게 세운다.

const THIN_HEIGHT = 84;
const AFFILIATION_SIZE = 14;
const DPS_SIZE = 14;
/** 예상 DPS 옆의 도움말 버튼이 차지하는 폭. */
const HELP = 26;
/** 예상 DPS 한 줄의 높이. 좁으면 배너를 이만큼 높인다. */
const DPS_LINE = 26;
/** 내 캐릭터의 발이 닿는 높이. 배경의 풀밭이다. */
const GROUND = 232;
/** 내 캐릭터는 도트가 고르게 보이도록 원본의 정확히 2배로 그린다. 글자 위에 세울 때만 1배다. */
const ZOOM = 2;
/** 원본의 폭과 높이. */
const LOOK_SIZE = 300;
/** 원본에서 발바닥이 있는 줄. */
const FEET = 200;
const PICTURE_RATIO = 782 / 642;
/** 얼굴 가운데에서 머리 옆까지의 폭. 일러스트 폭에 대한 비율이다. */
const HALF_FACE = 0.14;
const GAP = 24;
/** 위아래로 나눌 때 얼굴이 이보다 낮으면 흰 막에 가려진다. */
const STACKED_FACE = 64;
/** 내 캐릭터를 세우려고 일러스트를 오른쪽으로 밀 수 있는 폭. */
const MAX_PUSH = 120;
/** 이름 앞의 방패와 월드 이름 앞의 아이콘이 차지하는 폭. */
const SHIELD = 43;
const WORLD = 20;
/** 이보다 옅은 점은 그림자나 번진 가장자리로 본다. */
const FAINT = 24;
/** 넥슨이 그림의 점을 읽지 못하게 하면 쓰는 자리. 무기까지 든 흔한 폭이다. */
const USUAL_BODY = { x: 104, y: 120, width: 92, height: 80 };

const picture = height => ({ width: height * PICTURE_RATIO, height });
const hidesFace = (width, left, size, face) => left + size.width * (face.x + HALF_FACE) > width;
const textWidth = (text, nameSize, powerSize) => Math.max(SHIELD + text.name * nameSize, WORLD + text.affiliation * AFFILIATION_SIZE, text.power * powerSize, text.dps ? text.dps * DPS_SIZE + HELP : 0);

/**
 * 개요의 배너. text 는 글자 크기 1 일 때의 폭(예상 DPS 가 없으면 dps 는 0), face 는 일러스트에서 얼굴의 자리(비율),
 * body 는 원본에서 내 캐릭터가 차지하는 자리이고 그림이 없으면 null 이다.
 */
export function full(width, text, face, body) {
    const wide = beside(width, text, face, body, { powerSize: 44, height: 326, y: -22, lift: 0 });
    if (width >= 600 && (wide.character || !body)) return hidesFace(width, wide.illustration.x, wide.illustration, face) ? stacked(width, text, face, body) : wide;
    const lift = text.dps ? DPS_LINE : 0;
    const narrow = beside(width, text, face, body, { powerSize: 34, height: 240, y: 10 + lift, lift });
    if (width < 480 || hidesFace(width, narrow.illustration.x, narrow.illustration, face)) return stacked(width, text, face, body);
    narrow.character ??= above(28, 88, narrow.illustration, face, body);
    return narrow;
}

/** 글자, 내 캐릭터, 일러스트를 옆으로 나란히 둔다. lift 는 배너가 높아진 만큼이다. */
function beside(width, text, face, body, { powerSize, height, y, lift }) {
    const textRight = 28 + textWidth(text, 30, powerSize);
    const size = picture(height);
    const rest = width - 26 - size.width;
    let left = Math.max(rest, textRight);
    let character = null;
    if (body) {
        const from = textRight + GAP;
        const drawn = body.width * ZOOM;
        const roomy = Math.max(rest, from + drawn - (face.x - HALF_FACE) * size.width);
        if (roomy - rest <= MAX_PUSH && !hidesFace(width, roomy, size, face)) {
            left = Math.max(roomy, textRight);
            character = { x: Math.round(Math.max(from, left - drawn - GAP)), y: GROUND + lift - (FEET - body.y) * ZOOM, width: drawn, height: body.height * ZOOM, zoom: ZOOM };
        }
    }
    return { powerSize, illustration: { x: left, y, ...size }, character, textRight, isStacked: false, isTall: lift > 0 };
}

/** 옆에 자리가 없을 때. 글자 위의 빈 곳에 원본 크기로 세운다. ground 는 발이 닿는 높이이고, 일러스트의 얼굴을 가리면 두지 않는다. */
function above(x, ground, illustration, face, body) {
    if (!body || x + body.width > illustration.x + (face.x - HALF_FACE) * illustration.width) return null;
    return { x, y: ground - (FEET - body.y), width: body.width, height: body.height, zoom: 1 };
}

/** 개요가 아닌 화면의 얇은 배너. 얼굴까지 보일 자리가 없으면 일러스트를 두지 않는다. 휴대폰에서는 더 낮다(character.css). */
export function thin(width, text, face, bannerHeight = THIN_HEIGHT) {
    const textRight = Math.min(22 + textWidth(text, 22, 0), width - 22);
    const beside = height => {
        const size = picture(height);
        const left = Math.max(width - 20 - size.width, textRight);
        return hidesFace(width, left, size, face) ? null : { x: left, y: bannerHeight / 2 - face.y * height, ...size };
    };
    return { illustration: beside(270) ?? beside(200), character: null, textRight, isStacked: false, isTall: false };
}

/** 일러스트는 오른쪽 위에, 글자는 아래에 둔다. */
function stacked(width, text, face, body) {
    const size = picture(200);
    const illustration = { x: width - size.width + 10, y: Math.min(-4, STACKED_FACE - face.y * size.height), ...size };
    return {
        powerSize: Math.min(34, Math.max(24, (width - 40) / Math.max(1, text.power))),
        illustration,
        character: above(20, 96, illustration, face, body),
        textRight: width,
        isStacked: true,
        isTall: text.dps > 0,
    };
}

/** 넥슨은 그림을 주지 못하면 오류 대신 크기가 다른 빈 그림을 준다. 그것은 없는 것으로 친다. */
const isLook = image => image.naturalWidth === LOOK_SIZE && image.naturalHeight === LOOK_SIZE;

const resized = globalThis.ResizeObserver && new ResizeObserver(entries => entries.forEach(entry => arrange(entry.target)));

/** 폭이 바뀌거나 서체와 그림이 오면 자리를 다시 정한다. */
export function watchBanner(banner) {
    resized.observe(banner);
    document.fonts.load("700 30px Maplestory", banner.textContent).then(() => arrange(banner), () => {});
    const look = banner.querySelector(".look");
    if (!look) return;
    look.addEventListener("load", () => arrange(banner));
    loadLook(look);
}

/**
 * 캐릭터가 차지하는 자리를 재려면 그림의 점을 읽어야 해 CORS 로 받는다. 그런데 넥슨은 CDN 에 없는 그림을 CORS 로 부르면 빈 그림을 주고,
 * CDN 이 그것을 몇 시간씩 남겨 그냥 불러도 빈 그림이 온다. 그냥 먼저 받아 CDN 에 제 그림이 남게 한다.
 */
async function loadLook(look) {
    const address = await loadPlain(look.dataset.address);
    if (!address) return;
    // CORS 로는 받지 못하면 점을 읽는 것만 포기하고 그림은 보인다.
    const giveUp = () => look.removeAttribute("crossorigin");
    look.addEventListener("error", giveUp, { once: true });
    look.addEventListener("load", () => {
        if (!isLook(look)) giveUp();
    }, { once: true });
    look.crossOrigin = "anonymous";
    look.src = address;
}

/**
 * CORS 없이 받아 보고, 캐릭터가 그려진 그림의 주소를 돌려준다. 받지 못했으면 없다.
 * 이미 CDN 에 빈 그림이 남은 것은 선 자세의 다음 프레임으로 부른다. CDN 에 따로 남아 제 그림이 온다.
 */
export async function loadPlain(address) {
    const plain = await loadImage(address);
    if (!plain || isLook(plain)) return plain && address;
    const next = nextFrame(address);
    const image = await loadImage(next);
    return image && isLook(image) ? next : undefined;
}

const loadImage = address => new Promise(resolve => {
    const image = new Image();
    image.addEventListener("load", () => resolve(image));
    image.addEventListener("error", () => resolve(undefined));
    image.src = address;
});

function nextFrame(address) {
    const url = new URL(address);
    url.searchParams.set("action", "A00.1");
    return url.href;
}

/** 폭이나 글자가 바뀐 뒤에 부른다. */
export function arrange(banner) {
    const width = banner.clientWidth;
    // 다른 탭을 보고 있으면 폭이 없다. 보일 때 다시 부른다.
    if (width === 0) return;
    const { faceX, faceY } = banner.dataset;
    const face = { x: Number(faceX), y: Number(faceY) };
    const [name, affiliation, power, dps] = [".name h2", ".affiliation", ".power", ".dps p"].map(part => unitWidth(banner.querySelector(part)));
    const text = { name, affiliation, power, dps };
    const look = banner.querySelector(".look");
    const body = look && isLook(look) ? bodyOf(look) : null;
    const layout = banner.classList.contains("full") ? full(width, text, face, body) : thin(width, text, face, banner.clientHeight);

    banner.classList.toggle("stacked", layout.isStacked);
    banner.classList.toggle("tall", layout.isTall);
    banner.style.setProperty("--text-end", `${Math.min(1, layout.textRight / width) * 100}%`);
    if (layout.powerSize) banner.querySelector(".power").style.fontSize = `${layout.powerSize}px`;
    place(banner.querySelector(".illustration"), layout.illustration);
    place(look, layout.character && {
        x: layout.character.x - body.x * layout.character.zoom,
        y: layout.character.y - body.y * layout.character.zoom,
        width: look.naturalWidth * layout.character.zoom,
        height: look.naturalHeight * layout.character.zoom,
    });
}

function place(image, at) {
    if (!image) return;
    image.hidden = !at;
    if (!at) return;
    Object.assign(image.style, { left: `${at.x}px`, top: `${at.y}px`, width: `${at.width}px`, height: `${at.height}px` });
}

/** 글자 크기 1 일 때의 폭. */
function unitWidth(line) {
    if (!line) return 0;
    const pen = document.createElement("canvas").getContext("2d");
    const { fontWeight, fontFamily } = getComputedStyle(line);
    pen.font = `${fontWeight} 100px ${fontFamily}`;
    return pen.measureText(line.textContent.replace(/\s+/g, " ").trim()).width / 100;
}

/** 캐릭터가 그려진 자리(원본 픽셀). 원본은 둘레가 넓게 비어 있고 장비에 따라 크기가 달라 비치지 않는 곳을 잰다. */
function bodyOf(image) {
    const { naturalWidth: width, naturalHeight: height } = image;
    const pen = Object.assign(document.createElement("canvas"), { width, height }).getContext("2d");
    pen.drawImage(image, 0, 0);
    let points;
    try {
        points = pen.getImageData(0, 0, width, height).data;
    } catch {
        return USUAL_BODY;
    }
    let [left, top, right, bottom] = [width, height, -1, -1];
    for (let y = 0; y < height; y++) {
        for (let x = 0; x < width; x++) {
            if (points[(y * width + x) * 4 + 3] < FAINT) continue;
            [left, right, top, bottom] = [Math.min(left, x), Math.max(right, x), Math.min(top, y), y];
        }
    }
    return right < 0 ? null : { x: left, y: top, width: right - left + 1, height: bottom - top + 1 };
}
