import MapleModels
import SwiftUI

/// 장비·펫·캐시 아이템의 만료일 보드.
struct ExpirationView: View {
    let items: [ExpirationItem]?
    let isLoading: Bool
    @State private var category: ExpirationItem.Category?

    var body: some View {
        if let items {
            let filtered = category.map { selected in items.filter { $0.category == selected } } ?? items
            VStack(spacing: 0) {
                HStack(spacing: 8) {
                    filterButton("전체 (\(items.count))", target: nil)
                    ForEach(ExpirationItem.Category.allCases, id: \.self) { kind in
                        let count = items.count { $0.category == kind }
                        filterButton("\(kind.rawValue) (\(count))", target: kind)
                    }
                    Spacer()
                }
                .padding(.horizontal, 20)
                .padding(.vertical, 12)

                if filtered.isEmpty {
                    ContentUnavailableView("기간제 항목이 없습니다", systemImage: "calendar.badge.checkmark")
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                } else {
                    ScrollView {
                        LazyVStack(spacing: 0) {
                            ForEach(Array(filtered.enumerated()), id: \.element.id) { index, item in
                                if index > 0 { Divider() }
                                ExpirationRow(item: item)
                            }
                        }
                        .panel(padding: 0)
                        .padding(.horizontal, 20)
                        .padding(.bottom, 20)
                    }
                }
            }
        } else if isLoading {
            ProgressView()
        } else {
            ContentUnavailableView("아직 불러온 만료일 정보가 없습니다", systemImage: "calendar.badge.exclamationmark")
        }
    }

    private func filterButton(_ title: String, target: ExpirationItem.Category?) -> some View {
        Button(title) { category = target }
            .buttonStyle(.bordered)
            .tint(category == target ? Theme.maple : .secondary)
    }
}

private struct ExpirationRow: View {
    let item: ExpirationItem

    var body: some View {
        HStack(spacing: 14) {
            AsyncImage(url: item.iconURL) { phase in
                if let image = phase.image {
                    image.resizable().interpolation(.none).scaledToFit()
                } else {
                    Color.clear
                }
            }
            .frame(width: 36, height: 36)
            .padding(4)
            .background(Theme.background, in: .rect(cornerRadius: 6))
            .overlay { RoundedRectangle(cornerRadius: 6).strokeBorder(Theme.line) }

            VStack(alignment: .leading, spacing: 3) {
                Text(item.name).fontWeight(.medium).lineLimit(1)
                Text("\(item.category.rawValue) · \(item.slot)").font(.caption).foregroundStyle(.secondary)
            }
            Spacer()
            VStack(alignment: .trailing, spacing: 3) {
                Text(badgeText)
                    .font(.callout.weight(.semibold))
                    .monospacedDigit()
                    .foregroundStyle(badgeColor)
                Text(dateText)
                    .font(.caption)
                    .monospacedDigit()
                    .foregroundStyle(.secondary)
            }
        }
        .padding(.horizontal, 20)
        .padding(.vertical, 12)
    }

    private var daysLeft: Int? {
        guard case .at(let date) = item.expiry else { return nil }
        return Calendar.current.dateComponents([.day], from: Calendar.current.startOfDay(for: .now), to: Calendar.current.startOfDay(for: date)).day
    }

    private var badgeText: String {
        switch item.expiry {
        case .expired: return "만료됨"
        case .at:
            guard let days = daysLeft else { return "" }
            if days < 0 { return "만료됨" }
            if days == 0 { return "오늘 만료" }
            return "D-\(days)"
        }
    }

    private var badgeColor: Color {
        switch item.expiry {
        case .expired: .red
        case .at:
            if let days = daysLeft, days <= 7 { Theme.maple }
            else { .primary }
        }
    }

    private var dateText: String {
        switch item.expiry {
        case .expired: "기간 만료"
        case .at(let date): date.formatted(.dateTime.year().month().day().hour().minute())
        }
    }
}
