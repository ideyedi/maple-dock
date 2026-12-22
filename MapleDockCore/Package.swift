// swift-tools-version: 6.2
import PackageDescription

let package = Package(
    name: "MapleDockCore",
    platforms: [.macOS(.v26), .iOS(.v26)],
    products: [
        .library(name: "MapleDockCore", targets: ["MapleDockCore"])
    ],
    targets: [
        .target(name: "MapleDockCore"),
        .testTarget(
            name: "MapleDockCoreTests",
            dependencies: ["MapleDockCore"],
            resources: [.copy("Fixtures")]
        ),
    ]
)
