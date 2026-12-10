plugins { id("com.android.application"); id("org.jetbrains.kotlin.plugin.compose") }
android {
    // -Ppublica genera la variante para regalar: sin Google Drive, sin permiso de Internet y con otro identificador.
    val publica = providers.gradleProperty("publica").isPresent
    namespace = "com.kolopenco.croquizador"
    compileSdk = 36
    defaultConfig {
        applicationId = if (publica) "com.kolopenco.croquizador.publica" else "com.kolopenco.croquizador"
        buildConfigField("boolean", "DRIVE", "${!publica}")
        minSdk = 26
        targetSdk = 36
        versionCode = 10
        versionName = "0.8.2"
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
    }
    buildFeatures { compose = true; buildConfig = true }
    if (publica) sourceSets.getByName("release").manifest.srcFile("src/publica/AndroidManifest.xml")
    compileOptions { sourceCompatibility = JavaVersion.VERSION_17; targetCompatibility = JavaVersion.VERSION_17 }
    buildTypes { release { isMinifyEnabled = false; if (publica) signingConfig = signingConfigs.getByName("debug") } }
}
dependencies {
    implementation(project(":core"))
    implementation("com.google.code.gson:gson:2.11.0")
    implementation("androidx.activity:activity-compose:1.12.3")
    implementation("androidx.lifecycle:lifecycle-viewmodel-ktx:2.10.0")
    implementation("androidx.lifecycle:lifecycle-viewmodel-compose:2.10.0")
    implementation("androidx.compose.ui:ui:1.9.0")
    implementation("androidx.compose.foundation:foundation:1.9.0")
    implementation("androidx.compose.material3:material3:1.3.0")
    implementation("androidx.webkit:webkit:1.14.0")
    implementation("com.google.zxing:core:3.5.4")
    implementation("com.tom-roush:pdfbox-android:2.0.27.0")
    implementation("com.google.android.gms:play-services-auth:22.0.0")
    testImplementation("junit:junit:4.13.2")
    androidTestImplementation("androidx.test:runner:1.7.0")
    androidTestImplementation("androidx.test:rules:1.7.0")
    androidTestImplementation("androidx.test.ext:junit:1.3.0")
    androidTestImplementation("androidx.compose.ui:ui-test-junit4:1.9.0")
    androidTestImplementation("androidx.test.espresso:espresso-core:3.7.0")
}
