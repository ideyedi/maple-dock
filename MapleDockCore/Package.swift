// swift-tools-version: 6.2
import PackageDescription

let settings: [SwiftSetting] = [.enableUpcomingFeature("MemberImportVisibility")]

let package = Package(
    name: "MapleDockCore",
    platforms: [.macOS(.v26), .iOS(.v26)],
    products: [
        .library(name: "MapleDockCore", targets: ["MapleModels", "MapleOpenAPI", "MapleStorage", "MapleSync", "MapleUpdate"])
    ],
    targets: [
        // 호출과 저장은 서로 모른다. 둘을 잇는 일은 MapleSync 만 한다.
        .target(name: "MapleModels", swiftSettings: settings),
        .target(name: "MapleOpenAPI", dependencies: ["MapleModels"], swiftSettings: settings),
        .target(name: "MapleStorage", dependencies: ["MapleModels"], swiftSettings: settings),
        .target(name: "MapleSync", dependencies: ["MapleModels", "MapleOpenAPI", "MapleStorage"], swiftSettings: settings),
        // 넥슨 키와 호출 제한기에 닿지 않게 다른 모듈을 참조하지 않는다.
        .target(name: "MapleUpdate", swiftSettings: settings),
        .testTarget(
            name: "MapleDockCoreTests",
            dependencies: ["MapleModels", "MapleOpenAPI", "MapleStorage", "MapleSync", "MapleUpdate"],
            resources: [.copy("Fixtures")],
            swiftSettings: settings
        ),
    ]
)
