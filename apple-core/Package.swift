// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "QuarkBoxCore",
    defaultLocalization: "zh-Hans",
    platforms: [
        .macOS(.v13),
        .iOS(.v16)
    ],
    products: [
        .library(name: "QuarkBoxCore", targets: ["QuarkBoxCore"])
    ],
    targets: [
        .target(
            name: "QuarkBoxCore",
            path: "Sources/QuarkBoxCore",
            resources: [
                .process("Resources")
            ],
            linkerSettings: [
                .linkedFramework("Network"),
                .linkedFramework("CoreGraphics"),
                .linkedFramework("ImageIO", .when(platforms: [.macOS, .iOS])),
                .linkedFramework("CoreVideo", .when(platforms: [.macOS, .iOS]))
            ]
        )
    ]
)
