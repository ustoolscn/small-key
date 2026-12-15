// swift-tools-version: 5.10
import PackageDescription

let package = Package(
    name: "SmallKey",
    platforms: [.macOS(.v14)],
    targets: [
        .executableTarget(name: "SmallKey", path: "macOS/Sources", resources: [.process("Assets")]),
        .testTarget(name: "SmallKeyTests", dependencies: ["SmallKey"], path: "tests/macOS")
    ]
)
