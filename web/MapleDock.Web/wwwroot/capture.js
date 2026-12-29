// 캡처한 그림에서 글자를 읽는다. 그림은 이 브라우저를 떠나지 않는다. 인식기(ocr 폴더, 약 7.5MB)는 처음 읽을 때 우리 서버에서 받는다.
import { readTooltip } from "./tooltip.js";

/** 이보다 넓으면 화면을 통째로 캡처한 것이다. */
const WHOLE_SCREEN = 1500;
/**
 * 게임의 글씨는 원본에서 11px 쯤이라 키워야 읽힌다. 설명 창의 폭(원본 370px 쯤)으로 캡처의 배율을 짐작해 차례로 해 본다.
 * 점으로 된 글씨라 정수로 키운 것이 가장 잘 읽힌다. 아주 넓으면 화면을 통째로 캡처한 것이다.
 */
const scalesFor = width => width <= 500 ? [3, 4, 2, 3.5] : width <= 800 ? [2, 3, 1.5, 2.5] : width <= WHOLE_SCREEN ? [1, 1.5, .75, 2] : [2, 3, 2.5];
/** 화면 전체를 캡처한 것도 받되 메모리를 다 쓰지 않게 한다. */
const MAX_PIXELS = 16_000_000;

let opening;

function open() {
    opening ??= import("/ocr/tesseract.esm.min.js")
        .then(({ default: tesseract }) => new Promise((resolve, reject) => {
            // 글자 자료를 받지 못하면 createWorker 의 약속은 끝나지 않고 errorHandler 만 불린다.
            const errorHandler = message => reject(new Error(message));
            tesseract.createWorker("kor+eng", 1, { workerPath: "/ocr/worker.min.js", corePath: "/ocr/tesseract-core-simd-lstm.js", langPath: "/ocr", workerBlobURL: false, cacheMethod: "none", errorHandler }).then(resolve, reject);
        }))
        .catch(error => {
            opening = undefined;
            throw error;
        });
    return opening;
}

function draw(image, { x, y, width, height }, scale) {
    const canvas = document.createElement("canvas");
    canvas.width = Math.round(width * scale);
    canvas.height = Math.round(height * scale);
    const context = canvas.getContext("2d", { willReadFrequently: true });
    context.imageSmoothingQuality = "high";
    context.drawImage(image, x, y, width, height, 0, 0, canvas.width, canvas.height);
    return { canvas, context, pixels: context.getImageData(0, 0, canvas.width, canvas.height) };
}

/** 어느 색의 글씨든 흰 바탕의 검은 글씨로 바꾼다. */
function flatten({ canvas, context, pixels: { data } }, isDark) {
    const flat = context.createImageData(canvas.width, canvas.height);
    for (let i = 0; i < data.length; i += 4) {
        flat.data[i] = flat.data[i + 1] = flat.data[i + 2] = isDark ? 255 - Math.max(data[i], data[i + 1], data[i + 2]) : Math.min(data[i], data[i + 1], data[i + 2]);
        flat.data[i + 3] = 255;
    }
    context.putImageData(flat, 0, 0);
}

/** 글자 하나의 색. 바탕과 가장 다른 점들만 본다. */
function colorOf({ data, width }, { x0, y0, x1, y1 }, isDark) {
    const dots = [];
    for (let y = y0; y < y1; y++) {
        for (let x = x0; x < x1; x++) {
            const i = (y * width + x) * 4, rgb = [data[i], data[i + 1], data[i + 2]];
            dots.push([isDark ? Math.max(...rgb) : 255 - Math.min(...rgb), rgb]);
        }
    }
    if (!dots.length) return "plain";
    dots.sort((a, b) => b[0] - a[0]);
    const strong = dots.slice(0, Math.max(1, Math.round(dots.length * .15)));
    const [r, g, b] = [0, 1, 2].map(i => strong.reduce((sum, [, rgb]) => sum + rgb[i], 0) / strong.length);
    const most = Math.max(r, g, b), least = Math.min(r, g, b);
    if ((most - least) / most < .2) return "plain";
    return g === most && g - r > (most - least) * .5 ? "added" : "other";
}

/** 인식기가 돌려준 줄을 글자와 색의 줄로 바꾼다. */
const lettersOf = (line, pixels, isDark) => line.words.flatMap((word, i) => [...i ? [{ char: " ", color: "plain" }] : [], ...word.symbols.flatMap(({ text, bbox }) => {
    const color = colorOf(pixels, bbox, isDark);
    return [...text].map(char => ({ char, color }));
})]);

/** 옵션이 적힌 줄만 두른 자리. 위아래로 한 줄쯤 남긴다. */
function areaOf(lines, { x, y, width, height }, scale) {
    const edge = (pick, side) => pick(...lines.map(line => line.bbox[side] / scale));
    const margin = 1.5 * Math.max(...lines.map(({ bbox }) => (bbox.y1 - bbox.y0) / scale));
    const left = Math.max(edge(Math.min, "x0") - margin, 0), top = Math.max(edge(Math.min, "y0") - margin, 0);
    return { x: x + left, y: y + top, width: Math.min(edge(Math.max, "x1") + margin, width) - left, height: Math.min(edge(Math.max, "y1") + margin, height) - top };
}

/** 합이 맞게 읽은 것이 둘 이상 같아야 믿는다. "+120" 과 "+113" 의 1 을 함께 빠뜨리면 합은 맞는다. */
export function agreed(readings) {
    const sure = readings.filter(reading => reading.isSure);
    const count = reading => sure.filter(other => other.total === reading.total && other.base === reading.base && other.added === reading.added).length;
    const [best = readings.at(-1)] = sure.toSorted((a, b) => count(b) - count(a));
    return { ...best, isSure: count(best) >= 2 };
}

/** 캡처의 바탕이 어두운가. 화면을 통째로 캡처했으면 둘레가 밝아도 설명 창은 어둡다고 본다. */
function isMostlyDark(image) {
    if (image.width > WHOLE_SCREEN) return true;
    const { data } = draw(image, { x: 0, y: 0, width: image.width, height: image.height }, Math.min(1, 100 / image.width)).pixels;
    let sum = 0;
    for (let i = 0; i < data.length; i += 4) sum += Math.max(data[i], data[i + 1], data[i + 2]);
    return sum / (data.length / 4) < 128;
}

/** 한 바탕으로 배율을 바꿔 가며 읽는다. 두 배율로 보아도 옵션이 적힌 줄이 없으면 그만둔다. */
async function readOn(isDark, worker, image, needed, signal) {
    const readings = {};
    let level, unnamed = [], hasRows = false;
    let area = { x: 0, y: 0, width: image.width, height: image.height };
    const options = () => Object.fromEntries(Object.entries(readings).map(([name, all]) => [name, agreed(all)]));
    for (const [turn, wanted] of scalesFor(image.width).entries()) {
        signal?.throwIfAborted();
        const scale = Math.min(wanted, Math.sqrt(MAX_PIXELS / (area.width * area.height)));
        const drawn = draw(image, area, scale);
        flatten(drawn, isDark);
        const { data } = await worker.recognize(drawn.canvas, {}, { blocks: true, text: false });
        const lines = (data.blocks ?? []).flatMap(block => block.paragraphs).flatMap(paragraph => paragraph.lines);
        const read = readTooltip(lines.map(line => lettersOf(line, drawn.pixels, isDark)));
        for (const [name, option] of Object.entries(read.options)) (readings[name] ??= []).push(option);
        level ??= read.level;
        if (read.rows.length) {
            unnamed = read.unnamed;
            if (!hasRows) area = areaOf(read.rows.map(row => lines[row]), area, scale);
            hasRows = true;
        }
        if (turn && !hasRows) break;
        // 급수에 쓰지 않는 옵션까지 또렷해지기를 기다리지 않는다.
        const found = options();
        if (turn && Object.keys(found).length && !unnamed.length && needed.every(name => found[name]?.isSure ?? true)) break;
    }
    return { options: options(), level, unnamed };
}

/**
 * 그림(ImageBitmap)에서 장비의 옵션을 읽는다. 옵션마다 readTooltip 의 값이고, 하나도 찾지 못하면 options 가 비어 있다.
 * needed 는 꼭 필요한 옵션의 이름이다. unnamed 는 추가옵션이 있는데 이름을 읽지 못한 줄의 값이다.
 */
export async function readCapture(image, needed, signal) {
    const worker = await open();
    const isDark = isMostlyDark(image);
    const count = ({ options }) => Object.values(options).filter(option => option.isSure).length;
    const first = await readOn(isDark, worker, image, needed, signal);
    // 믿을 값이 하나도 없으면 바탕을 잘못 짚었을 수 있다.
    const second = count(first) ? undefined : await readOn(!isDark, worker, image, needed, signal);
    signal?.throwIfAborted();
    return second && (count(second) || !Object.keys(first.options).length) ? second : first;
}
