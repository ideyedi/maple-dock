// 보스 얼굴의 자리와, 공지 그림에서 필요한 줄만 풀기. node --test 로 돌린다.
import assert from "node:assert/strict";
import fs from "node:fs";
import { test } from "node:test";
import { crc32, deflateSync } from "node:zlib";
import { cutPng, FACES } from "../MapleDock.Web/wwwroot/faces.js";

test("주소와 자리가 데스크톱과 같다", () => {
    const source = fs.readFileSync(new URL("../../windows/MapleDock.App/Shared/BossArt.cs", import.meta.url), "utf8");
    const board = source.match(/Board = "([^"]+)"/)[1];
    const order = [...source.match(/BoardOrder =\s*\[([^\]]+)\]/)[1].matchAll(/"([^"]+)"/g)].map(([, boss]) => boss);
    const [left, stepX, columns, top, stepY, rows, width, height] = source.match(/new\((\d+) \+ (\d+) \* \(index % (\d+)\), (\d+) \+ (\d+) \* \(index \/ (\d+)\), (\d+), (\d+)\)/).slice(1).map(Number);
    assert.deepEqual([rows, height], [columns, width]);
    const expected = Object.fromEntries(order.map((boss, index) => [boss, [board, left + stepX * (index % columns), top + stepY * Math.floor(index / columns), width]]));
    for (const [, boss, address, x, y, side, height] of source.matchAll(/\["([^"]+)"\] = \(At\("([^"]+)"\), new\((\d+), (\d+), (\d+), (\d+)\)\)/g)) {
        assert.equal(side, height);
        expected[boss] = [address, ...[x, y, side].map(Number)];
    }
    assert.equal(Object.keys(expected).length, 29);
    assert.deepEqual(FACES, expected);
});

const WIDTH = 7, HEIGHT = 12, AREA = { x: 2, y: 5, width: 3, height: 5 };
/** 자리마다 다른 값. 255 를 넘어 도는 것도 있다. */
const valueAt = (x, y, channel) => (x * 37 + y * 91 + channel * 53) % 256;
const expected = Array.from({ length: AREA.width * AREA.height * 4 }, (_, i) => valueAt(AREA.x + (i >> 2) % AREA.width, AREA.y + Math.floor((i >> 2) / AREA.width), i % 4));

/** 줄마다 필터 0~4 를 돌아가며 쓰고 IDAT 를 여럿으로 나눈 PNG. */
function png({ color = 6, interlace = 0, part = 20 } = {}) {
    const at = (x, y, channel) => x < 0 || y < 0 ? 0 : valueAt(x, y, channel);
    const rows = [];
    for (let y = 0; y < HEIGHT; y++) {
        rows.push(y % 5);
        for (let x = 0; x < WIDTH; x++) for (let channel = 0; channel < 4; channel++) {
            const [a, b, c] = [at(x - 1, y, channel), at(x, y - 1, channel), at(x - 1, y - 1, channel)];
            const nearest = [a, b, c].reduce((best, value) => Math.abs(a + b - c - value) < Math.abs(a + b - c - best) ? value : best);
            rows.push(at(x, y, channel) - [0, a, b, (a + b) >> 1, nearest][y % 5] & 255);
        }
    }
    const chunk = (type, data) => {
        const body = Buffer.concat([Buffer.from(type), data]), length = Buffer.alloc(4), check = Buffer.alloc(4);
        length.writeUInt32BE(data.length);
        check.writeUInt32BE(crc32(body));
        return Buffer.concat([length, body, check]);
    };
    const header = Buffer.alloc(13), packed = deflateSync(Buffer.from(rows));
    header.writeUInt32BE(WIDTH, 0);
    header.writeUInt32BE(HEIGHT, 4);
    header.set([8, color, 0, 0, interlace], 8);
    const parts = Array.from({ length: Math.ceil(packed.length / part) }, (_, i) => chunk("IDAT", packed.subarray(i * part, (i + 1) * part)));
    return Buffer.concat([Buffer.from("\x89PNG\r\n\x1a\n", "latin1"), chunk("IHDR", header), chunk("tEXt", Buffer.from("시험")), ...parts, chunk("IEND", Buffer.alloc(0))]);
}

/** 바이트를 size 개씩 흘려 주는 스트림. */
const streamOf = (bytes, size = bytes.length) => new ReadableStream({
    start(controller) {
        for (let at = 0; at < bytes.length; at += size) controller.enqueue(new Uint8Array(bytes.subarray(at, at + size)));
        controller.close();
    },
});

test("어떻게 나뉘어 와도 그 자리의 점만 남긴다", async () => {
    for (const size of [1, 7, 64, undefined]) assert.deepEqual([...await cutPng(streamOf(png(), size), AREA)], expected, `${size}`);
    assert.deepEqual([...await cutPng(streamOf(png({ part: 1000 })), AREA)], expected);
});

test("필요한 줄 아래는 오지 않아도 된다", async () => {
    const whole = png({ part: 1000 });
    const endless = new ReadableStream({ start: controller => controller.enqueue(new Uint8Array(whole.subarray(0, whole.length - 30))) });
    assert.deepEqual([...await cutPng(endless, AREA)], expected);
});

test("풀 수 없는 것이 오면 오류를 던진다", async () => {
    await assert.rejects(cutPng(streamOf(png({ color: 2 })), AREA), /다른 형식/);
    await assert.rejects(cutPng(streamOf(png({ interlace: 1 })), AREA), /다른 형식/);
    await assert.rejects(cutPng(streamOf(Buffer.from("<!DOCTYPE html><title>없는 그림</title>")), AREA), /다른 형식/);
    await assert.rejects(cutPng(streamOf(png()), { ...AREA, x: 5 }), /자를 자리가 없음/);
    await assert.rejects(cutPng(streamOf(png()), { ...AREA, y: 8 }), /자를 자리가 없음/);
    await assert.rejects(cutPng(streamOf(png().subarray(0, 120)), AREA), /끝까지 오지 않음/);
});
