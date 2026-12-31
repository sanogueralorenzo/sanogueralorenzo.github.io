plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.compose)
    alias(libs.plugins.metro)
}

android {
    namespace = "com.sanogueralorenzo.voice"
    compileSdk {
        version = release(37) { minorApiLevel = 2 }
    }

    defaultConfig {
        applicationId = "com.sanogueralorenzo.voice"
        minSdk = 37
        targetSdk = 37
        versionCode = 1
        versionName = "1.0"
    }

    buildTypes {
        release {
            isMinifyEnabled = false
            proguardFiles(
                getDefaultProguardFile("proguard-android-optimize.txt"),
                "proguard-rules.pro"
            )
        }
    }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_11
        targetCompatibility = JavaVersion.VERSION_11
    }
    buildFeatures {
        compose = true
        buildConfig = true
    }
}

dependencies {
    implementation(libs.androidx.core.ktx)
    implementation(libs.androidx.lifecycle.runtime.ktx)
    implementation(libs.androidx.lifecycle.runtime.compose)
    implementation(libs.androidx.activity.compose)
    implementation(platform(libs.androidx.compose.bom))
    implementation(libs.androidx.compose.ui)
    implementation(libs.androidx.compose.ui.graphics)
    implementation(libs.androidx.compose.material3)
    implementation(libs.androidx.compose.material.icons.extended)
    implementation(libs.androidx.navigation.compose)
    implementation(libs.androidx.datastore.preferences)
    implementation(libs.kotlinx.coroutines.android)
    implementation(libs.mavericks)
    implementation(libs.mavericks.compose)
    implementation(libs.okhttp)
    testImplementation(libs.junit)
    debugImplementation(libs.androidx.compose.ui.tooling)
}

val voice = rootDir.resolve("../../../voice")
val sessions = rootDir.resolve("../../engine/sessions/web")
val ndk = androidComponents.sdkComponents.sdkDirectory.map { it.dir("ndk/29.0.14206865") }
val buildVoice = tasks.register<Exec>("buildVoice") {
    workingDir(rootDir)
    commandLine("sh", "build-voice.sh", ndk.get().asFile)
    inputs.files(rootDir.resolve("build-voice.sh"), file("src/main/voice.c"))
    inputs.files(fileTree(voice) { include("core/src/**", "native/src/**", "*/Cargo.*", "native/voice.h") })
    outputs.dir(layout.buildDirectory.dir("generated/voice"))
}
val buildClient = tasks.register<Exec>("buildClient") {
    workingDir(sessions)
    commandLine("sh", "-c", "npm ci && npm run build")
    inputs.files(fileTree(sessions) { exclude("dist/**", "node_modules/**") }, voice.resolve("web"))
    outputs.dir(sessions.resolve("dist"))
}
val bundleClient = tasks.register<Sync>("bundleClient") {
    dependsOn(buildClient)
    from(sessions) { include("index.html", "*.png", "*.svg", "manifest.webmanifest") }
    from(sessions.resolve("dist")) { include("*.js", "*.css") }
    into(layout.buildDirectory.dir("generated/client/sessions"))
}
android.sourceSets.getByName("main").apply {
    jniLibs.directories.add(layout.buildDirectory.dir("generated/voice").get().asFile.path)
    assets.directories.add(layout.buildDirectory.dir("generated/client").get().asFile.path)
}
tasks.named("preBuild") { dependsOn(buildVoice, bundleClient) }
