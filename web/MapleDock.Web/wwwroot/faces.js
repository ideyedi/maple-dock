// 일정 탭의 보스 얼굴. 넥슨 Open API 가 주지 않아 메이플스토리 홈페이지의 공지 그림에서 얼굴만 잘라 쓴다. 키는 싣지 않는다.
// 주소와 자리는 데스크톱의 Shared/BossArt.cs 와 같고, 어긋나면 faces.test.mjs 가 실패한다.

const HOMEPAGE = "https://lwi.nexon.com/maplestory/";
/** 게임의 보스 창 아이콘 22개가 40픽셀 간격으로 놓인 공지. 876×30807 이라 통째로 풀면 100MB 를 넘는다. */
const BOARD = "2025/1023_board/3780C16A9F9A95C7.png";
const BOARD_ORDER = [
    "시그너스", "자쿰", "힐라", "핑크빈", "피에르", "반반",
    "블러디퀸", "매그너스", "벨룸", "파풀라투스", "스우", "데미안",
    "가디언 엔젤 슬라임", "루시드", "윌", "더스크", "진 힐라", "듄켈",
    "검은 마법사", "선택받은 세렌", "감시자 칼로스", "카링",
];
/** 공지에서 아이콘이 모인 자리. */
const ICONS = { x: 319, y: 9702, width: 230, height: 150 };

/** 보스마다 그림의 주소와 얼굴의 자리(x, y, 한 변). */
export const FACES = {
    ...Object.fromEntries(BOARD_ORDER.map((boss, index) => [boss, [BOARD, ICONS.x + 40 * (index % 6), ICONS.y + 40 * Math.floor(index / 6), 30]])),
    "최초의 대적자": ["2026/0212_destiny_DC8F1EFC4D0338C6/card_1_37195f44ca28722b.png", 115, 85, 130],
    "림보": ["2026/0212_destiny_DC8F1EFC4D0338C6/card_2_9bffd781cf0838c0.png", 97, 140, 220],
    "발드릭스": ["2026/0212_destiny_DC8F1EFC4D0338C6/card_3_4dc4d3f1dd4db0b7.png", 225, 75, 190],
    "찬란한 흉성": ["2025/1218_boss_E525CE871AA24A86/tab2/_cha2_9c3cd7c91df09d8f.png", 340, 350, 220],
    "유피테르": ["2025/1218_boss_E525CE871AA24A86/exception/_meta.jpg", 85, 90, 210],
    "벨로나": ["2026/0820_intro_102C2309E87231A2/exception/meta.jpg", 150, 60, 170],
    "시즌 보스 힐데": ["2026/1217_newBoss_AA60FF8DA2C9AD22/exception/meta.jpg", 130, 75, 170],
};

/** 얼굴이 화면에 들어올 때 받는다. 그 전과 받지 못했을 때는 서버가 그려 둔 이름의 첫 글자가 보인다. */
export function watchFaces(content) {
    const watcher = new IntersectionObserver(seen => {
        for (const { isIntersecting, target } of seen) {
            if (!isIntersecting) continue;
            watcher.unobserve(target);
            showFace(target);
        }
    });
    for (const portrait of content.querySelectorAll("[data-boss]")) {
        if (Object.hasOwn(FACES, portrait.dataset.boss)) watcher.observe(portrait);
    }
}

async function showFace(portrait) {
    const [address, x, y, side] = FACES[portrait.dataset.boss];
    const picture = await load(address);
    if (!picture) return;
    // 먼저 잘라야 줄일 때 옆의 점이 가장자리에 섞이지 않는다.
    const bitmap = await createImageBitmap(picture.bitmap, x - picture.x, y - picture.y, side, side);
    const face = document.createElement("canvas"), context = face.getContext("2d");
    // 보일 크기(app.css 의 44)로 그린다. 큰 것을 CSS 로 줄이면 거칠다.
    face.width = face.height = Math.round(44 * devicePixelRatio);
    context.imageSmoothingQuality = "high";
    context.drawImage(bitmap, 0, 0, face.width, face.height);
    portrait.replaceChildren(face);
}

const loading = new Map();

/** 자른 그림과 그것의 왼쪽 위 자리. 이 창에만 둔다. 받지 못한 것은 다음에 다시 받고, 받았는데 자를 수 없으면 다시 받지 않는다. */
function load(address) {
    if (!loading.has(address)) {
        loading.set(address, cut(address).catch(error => {
            if (["TypeError", "AbortError"].includes(error.name)) loading.delete(address);
        }));
    }
    return loading.get(address);
}

async function cut(address) {
    const stopping = new AbortController();
    const timer = setTimeout(() => stopping.abort(), 60_000);
    try {
        const response = await fetch(HOMEPAGE + address, { redirect: "error", signal: stopping.signal });
        if (!response.ok) throw new TypeError(`HTTP ${response.status}`);
        if (address === BOARD) return { bitmap: await createImageBitmap(new ImageData(await cutPng(response.body, ICONS), ICONS.width)), ...ICONS };
        const [, x, y, side] = Object.values(FACES).find(face => face[0] === address);
        const whole = await createImageBitmap(await response.blob());
        // 그림 밖을 자르면 오류 없이 투명한 그림이 온다. 그림이 바뀌었으면 자를 자리가 없을 수 있다.
        if (x + side > whole.width || y + side > whole.height) throw new Error("자를 자리가 없음");
        const bitmap = await createImageBitmap(whole, x, y, side, side);
        whole.close();
        return { bitmap, x, y };
    } finally {
        clearTimeout(timer);
        // 다 읽지 않은 공지 그림은 여기서 연결을 끊는다.
        stopping.abort();
    }
}

/** PNG 를 받는 대로 한 줄씩 풀어 필요한 자리의 RGBA 만 남기고, 그 아래는 읽지 않는다. 뜻밖의 형식이면 오류를 던진다. */
export async function cutPng(body, { x, y, width, height }) {
    const { header, packed } = await openPng(body);
    const [fullWidth, fullHeight] = [header.getUint32(0), header.getUint32(4)];
    // 8비트 RGBA 이고 줄을 건너뛰어 담지 않은 것만 푼다. 그림이 바뀌었으면 자를 자리가 없을 수 있다.
    if (header.getUint8(8) !== 8 || header.getUint8(9) !== 6 || header.getUint8(12) !== 0) throw new Error("다른 형식");
    if (x + width > fullWidth || y + height > fullHeight) throw new Error("자를 자리가 없음");

    const pixels = new Uint8ClampedArray(width * height * 4);
    let row = new Uint8Array(1 + fullWidth * 4), above = new Uint8Array(row.length);
    let filled = 0, at = 0;
    // Safari 는 스트림을 for await 로 읽지 못한다.
    const rows = packed.pipeThrough(new DecompressionStream("deflate")).getReader();
    for (;;) {
        const { value: bytes, done } = await rows.read();
        if (done) throw new Error("끝까지 오지 않음");
        for (let from = 0; from < bytes.length;) {
            const part = bytes.subarray(from, from + row.length - filled);
            row.set(part, filled);
            from += part.length;
            filled += part.length;
            if (filled < row.length) break;
            restore(row, above);
            if (at >= y) pixels.set(row.subarray(1 + x * 4, 1 + (x + width) * 4), (at - y) * width * 4);
            if (++at === y + height) {
                rows.cancel().catch(() => {});
                return pixels;
            }
            [row, above, filled] = [above, row, 0];
        }
    }
}

/** 첫 칸의 번호대로 왼쪽(a), 위(b), 왼쪽 위(c)의 값을 더해 원래 값으로 되돌린다. 한 점은 네 칸이다. */
function restore(row, above) {
    const filter = row[0];
    if (filter === 0) return;
    for (let i = 1; i < row.length; i++) {
        const a = i > 4 ? row[i - 4] : 0, b = above[i], c = i > 4 ? above[i - 4] : 0;
        if (filter === 1) row[i] += a;
        else if (filter === 2) row[i] += b;
        else if (filter === 3) row[i] += (a + b) >> 1;
        else {
            const [toA, toB, toC] = [Math.abs(b - c), Math.abs(a - c), Math.abs(a + b - 2 * c)];
            row[i] += toA <= toB && toA <= toC ? a : toB <= toC ? b : c;
        }
    }
}

/** 머리(IHDR)와, 이어지는 IDAT 의 내용만 흘려 주는 스트림. */
async function openPng(body) {
    const reader = body.getReader();
    let rest = new Uint8Array();
    const some = async most => {
        while (rest.length === 0) {
            const { value, done } = await reader.read();
            if (done) throw new Error("끝까지 오지 않음");
            rest = value;
        }
        const part = rest.subarray(0, most);
        rest = rest.subarray(part.length);
        return part;
    };
    const take = async count => {
        const all = new Uint8Array(count);
        for (let at = 0; at < count;) {
            const part = await some(count - at);
            all.set(part, at);
            at += part.length;
        }
        return new DataView(all.buffer);
    };
    const chunk = async () => {
        const head = await take(8);
        return { length: head.getUint32(0), isPixels: head.getUint32(4) === 0x49444154 };
    };

    // PNG 가 아니면 뒤의 길이가 엉뚱한 큰 수라, 읽기 전에 멈춘다.
    const [signature, first] = [await take(8), await chunk()];
    if (signature.getUint32(0) !== 0x89504e47 || first.length !== 13) throw new Error("다른 형식");
    const header = await take(first.length);
    await take(4);
    let { length, isPixels } = await chunk();
    while (!isPixels) {
        await take(length + 4);
        ({ length, isPixels } = await chunk());
    }
    const packed = new ReadableStream({
        async pull(controller) {
            while (length === 0) {
                await take(4);
                ({ length, isPixels } = await chunk());
                if (!isPixels) return controller.close();
            }
            const part = await some(length);
            length -= part.length;
            controller.enqueue(part);
        },
    });
    return { header, packed };
}
