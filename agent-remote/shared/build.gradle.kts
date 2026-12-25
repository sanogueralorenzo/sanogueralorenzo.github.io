import org.jetbrains.compose.desktop.application.dsl.TargetFormat

plugins {
    kotlin("multiplatform")
    kotlin("plugin.serialization")
    id("com.android.kotlin.multiplatform.library")
    id("org.jetbrains.compose")
    id("org.jetbrains.kotlin.plugin.compose")
}

kotlin {
    android {
        namespace = "com.sanogueralorenzo.agentremote.shared"
        compileSdk { version = release(37) { minorApiLevel = 1 } }
        minSdk = 28
        androidResources.enable = true
    }
    jvm("desktop")
    listOf(iosArm64(), iosSimulatorArm64()).forEach {
        it.binaries.framework {
            baseName = "AgentRemote"
            isStatic = true
        }
    }
    wasmJs {
        browser { commonWebpackConfig { outputFileName = "remote.js" } }
        binaries.executable()
    }
    sourceSets {
        androidMain { kotlin.srcDir("src/jvmCommon/kotlin") }
        getByName("desktopMain").kotlin.srcDir("src/jvmCommon/kotlin")
        commonMain.dependencies {
            implementation("com.mikepenz:multiplatform-markdown-renderer-m3:0.46.0")
            implementation("androidx.lifecycle:lifecycle-runtime-compose:2.11.1")
            implementation("org.jetbrains.compose.components:components-resources:1.13.0")
            api("org.jetbrains.compose.material3:material3:1.13.0")
            implementation("org.jetbrains.compose.ui:ui:1.13.0")
            implementation("org.jetbrains.compose.foundation:foundation:1.13.0")
            implementation("org.jetbrains.kotlinx:kotlinx-serialization-json:1.13.0")
            api("io.ktor:ktor-client-core:3.6.3")
        }
        androidMain.dependencies { implementation("io.ktor:ktor-client-okhttp:3.6.3") }
        iosMain.dependencies { implementation("io.ktor:ktor-client-darwin:3.6.3") }
        wasmJsMain.dependencies { implementation("io.ktor:ktor-client-js:3.6.3") }
        getByName("desktopMain") {
            dependencies {
                implementation("io.ktor:ktor-client-okhttp:3.6.3")
                implementation("org.jetbrains.kotlinx:kotlinx-coroutines-swing:1.10.2")
            }
        }
    }
}

compose.resources {
    packageOfResClass = "remote.resources"
}

compose.desktop {
    application {
        mainClass = "remote.MainKt"
        nativeDistributions {
            targetFormats(TargetFormat.Dmg, TargetFormat.Msi, TargetFormat.Deb)
            packageName = "Agent Remote"
            packageVersion = "1.0.0"
            modules("java.desktop", "jdk.crypto.ec", "java.prefs")
            macOS {
                iconFile.set(project.file("remote.icns"))
                bundleID = "com.sanogueralorenzo.agentremote"
                infoPlist { extraKeysRawXml = "<key>NSMicrophoneUsageDescription</key><string>Dictate messages or record audio attachments.</string>" }
            }
        }
    }
}
