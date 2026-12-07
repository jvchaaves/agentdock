// swift-tools-version: 5.9
import PackageDescription

let package = Package(
    name: "AgentDock",
    platforms: [
        .macOS(.v14),
    ],
    products: [
        .executable(name: "AgentDock", targets: ["AgentDock"]),
        .executable(name: "AgentDockLauncher", targets: ["AgentDockLauncher"]),
        .executable(name: "AgentDockTests", targets: ["AgentDockTests"]),
        .library(name: "AgentDockCore", targets: ["AgentDockCore"]),
    ],
    targets: [
        .target(
            name: "AgentDockCore",
            linkerSettings: [
                .linkedFramework("AppKit"),
                .linkedFramework("CoreGraphics"),
            ]
        ),
        .executableTarget(
            name: "AgentDock",
            dependencies: ["AgentDockCore"],
            resources: [
                .process("Resources/AppIcon.icns"),
                .process("Resources/BrandMark.png"),
                .copy("Resources/mascot"),
                .copy("Resources/logos"),
                .copy("Resources/menubar"),
            ],
            linkerSettings: [
                .linkedFramework("AppKit"),
                .linkedFramework("SwiftUI"),
                .linkedFramework("Carbon"),
                .linkedFramework("ServiceManagement"),
            ]
        ),
        .executableTarget(
            name: "AgentDockLauncher",
            dependencies: ["AgentDockCore"],
            linkerSettings: [
                .linkedFramework("AppKit"),
            ]
        ),
        .executableTarget(
            name: "AgentDockTests",
            dependencies: ["AgentDockCore"],
            linkerSettings: [
                .linkedFramework("AppKit"),
            ]
        ),
    ]
)
