import java.util.Properties

buildscript {
    dependencies {
        // O AGP 9 já compila Kotlin, mas traz a versão 2.2.10. Esta linha sobe para a mesma do plugin do Compose.
        classpath("org.jetbrains.kotlin:kotlin-gradle-plugin:2.5.0")
    }
}

plugins {
    id("com.android.application") version "9.5.3" apply false
    id("org.jetbrains.kotlin.plugin.compose") version "2.5.0" apply false
}

// Opcional, só desta máquina: "build.dir" em local.properties tira a pasta de build de um caminho longo demais.
val localProperties = Properties().apply {
    val file = rootProject.file("local.properties")
    if (file.exists()) file.inputStream().use(::load)
}
localProperties.getProperty("build.dir")?.let { dir ->
    allprojects { layout.buildDirectory = file("$dir/$name") }
}
