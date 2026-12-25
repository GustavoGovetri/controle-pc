import java.util.Properties

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
}

val keystore = Properties().apply {
    val file = rootProject.file("keystore.properties")
    if (file.exists()) file.inputStream().use(::load)
}

android {
    namespace = "com.controlepc.app"
    compileSdk = 37
    buildToolsVersion = "37.0.0" // a padrão deste AGP é outra, e ele a baixaria sozinho

    defaultConfig {
        applicationId = "com.controlepc.app"
        minSdk = 26
        // 36 de propósito: com 37 o Android passa a exigir a permissão ACCESS_LOCAL_NETWORK.
        targetSdk = 36
        versionCode = 4
        versionName = "2.1.0"
    }

    signingConfigs {
        if (!keystore.isEmpty) {
            create("release") {
                storeFile = rootProject.file(keystore.getProperty("storeFile"))
                storePassword = keystore.getProperty("storePassword")
                keyAlias = keystore.getProperty("keyAlias")
                keyPassword = keystore.getProperty("keyPassword")
            }
        }
    }

    buildTypes {
        release {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
            signingConfig = signingConfigs.findByName("release")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    buildFeatures {
        compose = true
    }

    testOptions {
        unitTests.isReturnDefaultValues = true // SystemClock e afins, usados em Link
        unitTests.all { it.maxParallelForks = 4 }
    }

    lint {
        disable += "OldTargetApi" // targetSdk 36 é proposital
    }
}

dependencies {
    // Do Compose 1.13 (BOM 2026.11.01) em diante é preciso a plataforma 37.1; aqui há a 37.0.
    implementation(platform("androidx.compose:compose-bom:2026.09.00"))
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-extended") // o R8 deixa só os ícones usados
    implementation("androidx.activity:activity-compose:1.13.1")
    implementation("androidx.lifecycle:lifecycle-runtime-compose:2.11.1")
    implementation("com.google.android.gms:play-services-code-scanner:16.1.0")

    testImplementation("junit:junit:4.13.2")
    testImplementation("org.json:json:20261213") // no android.jar dos testes o org.json é só um esqueleto
}

// Os testes conferem os nomes de teclas e ícones com o contrato; se ele mudar, precisam rodar de novo.
tasks.withType<Test>().configureEach {
    inputs.file(rootProject.file("../PROTOCOLO.md"))
}
