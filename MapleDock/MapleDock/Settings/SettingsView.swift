import MapleOpenAPI
import SwiftUI

struct SettingsView: View {
    let access: APIAccess
    let update: UpdateModel
    let auction: AuctionSession

    var body: some View {
        Form {
            KeySection(access: access)
            LimitSection(access: access)
            AuctionLoginSection(session: auction)
            UpdateSection(update: update)
            Section {
                Text("Data based on NEXON Open API")
                    .foregroundStyle(.secondary)
            }
        }
        .formStyle(.grouped)
        .frame(width: 480)
        .fixedSize(horizontal: false, vertical: true)
    }
}

private struct KeySection: View {
    let access: APIAccess
    @State private var text = ""
    @State private var error: String?
    @State private var isConfirmingDelete = false

    var body: some View {
        Section {
            HStack {
                SecureField("API 키", text: $text, prompt: Text(isReady ? "새 키로 바꾸기" : "발급받은 키 붙여 넣기"))
                    .onSubmit(save)
                Button("저장", action: save)
                    .disabled(text.isEmpty)
            }
            if isReady {
                LabeledContent("키가 저장되어 있습니다") {
                    Button("삭제", role: .destructive) { isConfirmingDelete = true }
                }
            }
            if let error {
                Text(error).foregroundStyle(.red)
            }
        } footer: {
            HStack(alignment: .firstTextBaseline, spacing: 12) {
                Text("키는 이 Mac의 로그인 키체인에만 저장합니다. 이 Mac의 같은 계정에서 실행되는 다른 프로그램도 읽을 수 있습니다.")
                Spacer()
                Link("키 발급받기", destination: URL(string: "https://openapi.nexon.com/")!)
            }
            .font(.callout)
            .foregroundStyle(.secondary)
        }
        .confirmationDialog("저장된 API 키를 삭제할까요?", isPresented: $isConfirmingDelete) {
            Button("삭제", role: .destructive, action: delete)
        } message: {
            Text("받아 둔 캐릭터 기록은 남습니다.")
        }
    }

    private var isReady: Bool { access.keyState == .ready }

    private func save() {
        guard let key = APIKey(text) else {
            error = "키 형식이 아닙니다. 공백이나 한글이 섞였는지 확인해 주세요."
            return
        }
        perform("키체인에 저장하지 못했습니다.") {
            try await access.save(key)
            text = ""
        }
    }

    private func delete() {
        perform("키체인에서 삭제하지 못했습니다.") { try await access.deleteKey() }
    }

    private func perform(_ failure: String, _ action: @escaping () async throws -> Void) {
        Task {
            do {
                try await action()
                error = nil
            } catch {
                self.error = failure
            }
        }
    }
}

private struct LimitSection: View {
    let access: APIAccess
    @State private var perSecond: Int
    @State private var perDay: Int
    @State private var used: Int?

    init(access: APIAccess) {
        self.access = access
        _perSecond = State(initialValue: access.limits.perSecond)
        _perDay = State(initialValue: access.limits.perDay)
    }

    var body: some View {
        Section {
            TextField("초당", value: $perSecond, format: .number)
            TextField("하루", value: $perDay, format: .number)
            LabeledContent("오늘 쓴 횟수") {
                HStack {
                    if let used { Text(used, format: .number).monospacedDigit() }
                    Button("한도 적용", action: apply)
                        .disabled(entered == access.limits)
                }
            }
        } header: {
            Text("호출 한도")
        } footer: {
            Text("개발 단계 키는 초당 5건, 하루 1,000건입니다.")
                .font(.callout)
                .foregroundStyle(.secondary)
        }
        .task { used = await access.usedToday() }
    }

    private var entered: CallLimits { CallLimits(perSecond: perSecond, perDay: perDay) }

    private func apply() {
        let limits = entered
        perSecond = limits.perSecond
        perDay = limits.perDay
        Task { await access.apply(limits) }
    }
}
