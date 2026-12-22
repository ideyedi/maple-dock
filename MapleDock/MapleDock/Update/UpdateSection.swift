import MapleUpdate
import SwiftUI

struct UpdateSection: View {
    let update: UpdateModel

    var body: some View {
        Section {
            LabeledContent("현재 버전 \(update.current.description)") {
                HStack {
                    result.foregroundStyle(.secondary)
                    Button("새 버전 확인") { Task { await update.check() } }
                        .disabled(update.status == .checking)
                }
            }
            if let release = update.available {
                LabeledContent("새 버전 \(release.version.description)") {
                    Link("릴리스 페이지 열기", destination: release.page)
                        .foregroundStyle(Theme.maple)
                }
            }
        }
    }

    @ViewBuilder private var result: some View {
        switch update.status {
        case .idle: EmptyView()
        case .checking: Text("확인 중")
        case .latest: Text("최신 버전입니다")
        case .failed: Text("확인하지 못했습니다")
        }
    }
}
