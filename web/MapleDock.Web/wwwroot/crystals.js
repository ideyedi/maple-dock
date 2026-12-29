// 주간 보스의 결정 통계. 캐릭터마다의 셈은 서버가 Core 로 하고 여기서는 줄을 더해 글자로 만든다. 데스크톱의 WeeklyBossModel.TilesOf 와 같다.

/** 게임처럼 만 단위로 끊어 쓴다(KoreanNumber.cs). */
function grouped(number) {
    const parts = [];
    for (const unit of ["", "만", "억", "조"]) {
        if (number % 10_000 > 0) parts.unshift(`${number % 10_000}${unit}`);
        number = Math.floor(number / 10_000);
    }
    return parts.join(" ") || "0";
}

/**
 * 숫자 셋의 [값, 설명]. rows 는 줄마다의 data-crystals 다: 잡은 수, 그 값, 값을 모르는 수, 남은 값, 값을 모르는 남은 수.
 * 등록한 주간 보스가 없는 줄에는 뒤의 둘이 없다.
 */
export function tilesOf(rows, { cleared, meso, left, noWeekly, missing }) {
    const sum = [];
    for (const row of rows) for (const [index, number] of row.split(" ").entries()) sum[index] = (sum[index] ?? 0) + Number(number);
    const [count, value, unknown, leftValue, leftUnknown] = sum;
    const valued = (meso, unknown, note) => [meso === 0 && unknown > 0 ? "-" : grouped(meso), unknown > 0 ? note + missing.replace("0", unknown) : note];
    return [[String(count), cleared], valued(value, unknown, meso), leftValue === undefined ? ["-", noWeekly] : valued(leftValue, leftUnknown, left)];
}
