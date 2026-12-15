// swift-tools-version: 5.10
import PackageDescription

let package = Package(
    name: "SmallKey",
    platforms: [.macOS(.v14)],
    targets: [
        .target(name: "SmallKeyResources", path: "src/Shared", resources: [.process("Assets")]),
        .executableTarget(name: "SmallKey", dependencies: ["SmallKeyResources"], path: "src/macOS", exclude: ["Info.plist"]),
        .testTarget(name: "SmallKeyTests", dependencies: ["SmallKey"], path: "tests/macOS")
    ]
)
