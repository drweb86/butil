import com.android.build.api.dsl.ApplicationProductFlavor

plugins {
    id("com.android.application")
    id("org.jetbrains.kotlin.plugin.compose")
}

fun ApplicationProductFlavor.storeListing(
    listingUrl: String,
    rating: Boolean,
    ratingUri: String = "",
    storePackage: String = "",
    ratingAction: String = "",
    ratingExtra: String = "",
) {
    fun quote(value: String) = "\"" + value.replace("\\", "\\\\").replace("\"", "\\\"") + "\""
    buildConfigField("String", "STORE_LISTING_URL", quote(listingUrl))
    buildConfigField("boolean", "STORE_RATING", rating.toString())
    buildConfigField("String", "STORE_RATING_URI", quote(ratingUri))
    buildConfigField("String", "STORE_PACKAGE", quote(storePackage))
    buildConfigField("String", "STORE_RATING_ACTION", quote(ratingAction))
    buildConfigField("String", "STORE_RATING_EXTRA", quote(ratingExtra))
}

val screenshots = findProperty("screenshots")?.toString() == "true"

android {
    namespace = "com.siarheikuchuk.butil"
    compileSdk {
        version = release(37) {
            minorApiLevel = 2
        }
    }
    buildToolsVersion = "36.0.0"

    defaultConfig {
        applicationId = "com.siarheikuchuk.butil"
        minSdk = 24
        targetSdk = 36
        val defaultVersionCode = 20261228
        val defaultVersionName = "2026.12.28"
        versionCode = findProperty("appVersionCode")?.toString()?.toIntOrNull() ?: defaultVersionCode
        versionName = findProperty("appVersionName")?.toString()?.takeIf { it.isNotBlank() } ?: defaultVersionName
        testInstrumentationRunner = "androidx.test.runner.AndroidJUnitRunner"
        buildConfigField("boolean", "SCREENSHOTS", if (screenshots) "true" else "false")
        // Store captures use a separate id and English resources. Do not ship this build.
        if (screenshots) {
            applicationIdSuffix = ".screenshots"
            manifestPlaceholders["appLabel"] = "BUtil (screenshots)"
        } else {
            manifestPlaceholders["appLabel"] = "@string/app_name"
        }
    }

    // policy × store. Each store flavor embeds only its own listing URL.
    // A binary scan of the F-Droid APK must not find Play, RuStore, or AppGallery.
    flavorDimensions += "policy"
    flavorDimensions += "store"
    productFlavors {
        create("general") {
            dimension = "policy"
            isDefault = true
            buildConfigField("boolean", "CHINA_PIPL_POLICY", "false")
        }
        create("chinaPiplPolicy") {
            dimension = "policy"
            buildConfigField("boolean", "CHINA_PIPL_POLICY", "true")
        }
        create("fdroid") {
            dimension = "store"
            isDefault = true
            storeListing("https://f-droid.org/packages/com.siarheikuchuk.butil", rating = false)
        }
        create("google") {
            dimension = "store"
            storeListing(
                listingUrl = "https://play.google.com/store/apps/details?id=com.siarheikuchuk.butil",
                rating = true,
                ratingUri = "market://details?id=com.siarheikuchuk.butil",
                storePackage = "com.android.vending",
            )
        }
        create("rustore") {
            dimension = "store"
            storeListing(
                listingUrl = "https://www.rustore.ru/catalog/app/com.siarheikuchuk.butil",
                rating = true,
                ratingUri = "rustore://apps.rustore.ru/app/com.siarheikuchuk.butil",
                storePackage = "ru.vk.store",
            )
        }
        create("huawei") {
            dimension = "store"
            storeListing(
                listingUrl = "https://appgallery.huawei.com/app/C119872861",
                rating = true,
                ratingUri = "appmarket://details?id=com.siarheikuchuk.butil",
                storePackage = "com.huawei.appmarket",
                ratingAction = "com.huawei.appmarket.intent.action.AppDetail",
                ratingExtra = "APP_PACKAGENAME",
            )
        }
    }

    // The project-page button, its label, and the code that opens it are compiled
    // only into F-Droid, Google, and RuStore. The Huawei source set supplies an empty stub.
    sourceSets {
        getByName("main") {
            resources.directories.add(rootProject.projectDir.resolve("../../certs").canonicalPath)
        }
        listOf("fdroid", "google", "rustore").forEach { flavor ->
            getByName(flavor) {
                kotlin.directories.add("src/projectPage/java")
                res.directories.add("src/projectPage/res")
            }
        }
    }

    signingConfigs {
        val keystoreFile = System.getenv("ANDROID_KEYSTORE_FILE")
        if (!keystoreFile.isNullOrBlank()) {
            create("release") {
                storeFile = file(keystoreFile)
                storePassword = System.getenv("ANDROID_KEYSTORE_PASSWORD") ?: ""
                keyAlias = System.getenv("ANDROID_KEY_ALIAS") ?: ""
                keyPassword = System.getenv("ANDROID_KEY_PASSWORD") ?: ""
                enableV1Signing = true
                enableV2Signing = true
            }
        }
    }

    val playProguard = getDefaultProguardFile("proguard-android-optimize.txt")
    buildTypes {
        release {
            isMinifyEnabled = false
            signingConfig = signingConfigs.findByName("release")
        }
        // Google Play bundle only. The standalone APK and the RuStore and Huawei AABs stay unminified.
        create("play") {
            initWith(getByName("release"))
            matchingFallbacks += listOf("release")
            isMinifyEnabled = true
            proguardFiles(playProguard, "proguard-rules.pro")
            signingConfig = signingConfigs.findByName("release")
        }
    }

    compileOptions {
        isCoreLibraryDesugaringEnabled = true
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
    if (screenshots) {
        androidResources {
            localeFilters += "en"
        }
    }
    buildFeatures {
        compose = true
        buildConfig = true
    }

    testOptions {
        unitTests.isIncludeAndroidResources = true
    }

    // F-Droid
    dependenciesInfo {
        includeInApk = false
        includeInBundle = false
    }

    packaging {
        resources {
            excludes += "/META-INF/{AL2.0,LGPL2.1}"
            excludes += "META-INF/LICENSE.md"
            excludes += "META-INF/NOTICE.md"
            excludes += "META-INF/versions/9/OSGI-INF/MANIFEST.MF"
            pickFirsts += "META-INF/versions/9/OSGI-INF/MANIFEST.MF"
        }
    }
}

// F-Droid: AGP ArtProfile output (assets/dexopt/baseline.prof{,m}) is not
// bit-reproducible across builders, so signature copying fails.
tasks.whenTaskAdded {
    if (name.contains("ArtProfile")) {
        enabled = false
    }
}

abstract class CopyPrivacyPoliciesTask : DefaultTask() {
    @get:InputDirectory
    @get:PathSensitive(PathSensitivity.RELATIVE)
    abstract val sourceDir: DirectoryProperty

    @get:OutputDirectory
    abstract val outputDir: DirectoryProperty

    @TaskAction
    fun copyPolicies() {
        copyMdFiles(sourceDir.get().asFile, outputDir.get().asFile.resolve("privacy"))
    }

    private fun copyMdFiles(source: java.io.File, dest: java.io.File) {
        dest.deleteRecursively()
        dest.mkdirs()
        source.listFiles()
            ?.filter { it.isFile && it.extension.equals("md", ignoreCase = true) && !it.name.equals("README.md", ignoreCase = true) }
            ?.forEach { it.copyTo(dest.resolve(it.name), overwrite = true) }
    }
}

abstract class CopyThirdPartyNoticesTask : DefaultTask() {
    @get:InputFile
    @get:PathSensitive(PathSensitivity.RELATIVE)
    abstract val sourceFile: RegularFileProperty

    @get:InputFile
    @get:PathSensitive(PathSensitivity.RELATIVE)
    abstract val creditsFile: RegularFileProperty

    @get:OutputDirectory
    abstract val outputDir: DirectoryProperty

    @TaskAction
    fun copyNotice() {
        val dest = outputDir.get().asFile
        dest.mkdirs()
        sourceFile.get().asFile.copyTo(dest.resolve("THIRD-PARTY-NOTICES.md"), overwrite = true)
        creditsFile.get().asFile.copyTo(dest.resolve("CREDITS.md"), overwrite = true)
    }
}

abstract class CopyLicenseDocumentsTask : DefaultTask() {
    @get:InputDirectory
    @get:PathSensitive(PathSensitivity.RELATIVE)
    abstract val sourceDir: DirectoryProperty

    @get:InputDirectory
    @get:PathSensitive(PathSensitivity.RELATIVE)
    abstract val appendixDir: DirectoryProperty

    @get:OutputDirectory
    abstract val outputDir: DirectoryProperty

    @TaskAction
    fun copyLicenses() {
        copyMdFiles(sourceDir.get().asFile, outputDir.get().asFile.resolve("license"))
        copyMdFiles(appendixDir.get().asFile, outputDir.get().asFile.resolve("license/china-appendix"))
    }

    private fun copyMdFiles(source: java.io.File, dest: java.io.File) {
        dest.deleteRecursively()
        dest.mkdirs()
        source.listFiles()
            ?.filter { it.isFile && it.extension.equals("md", ignoreCase = true) && !it.name.equals("README.md", ignoreCase = true) }
            ?.forEach { it.copyTo(dest.resolve(it.name), overwrite = true) }
    }
}

androidComponents {
    beforeVariants { builder ->
        val policy = builder.productFlavors.firstOrNull { it.first == "policy" }?.second
        val store = builder.productFlavors.firstOrNull { it.first == "store" }?.second
        val china = policy == "chinaPiplPolicy"
        val huawei = store == "huawei"
        // Huawei AppGallery gets the China consent build. The other stores do not.
        if (china != huawei || (builder.buildType == "play" && store != "google")) {
            builder.enable = false
            return@beforeVariants
        }
        builder.hostTests[com.android.build.api.variant.HostTestBuilder.UNIT_TEST_TYPE]?.enable = true
    }
    onVariants { variant ->
        val copyPrivacyPolicies = tasks.register<CopyPrivacyPoliciesTask>(
            "copyPrivacyPolicies${variant.name.replaceFirstChar { it.uppercase() }}",
        ) {
            sourceDir.set(rootProject.projectDir.resolve("../../privacy/android"))
        }
        val copyThirdPartyNotices = tasks.register<CopyThirdPartyNoticesTask>(
            "copyThirdPartyNotices${variant.name.replaceFirstChar { it.uppercase() }}",
        ) {
            sourceFile.set(rootProject.projectDir.resolve("THIRD-PARTY-NOTICES.md"))
            creditsFile.set(rootProject.projectDir.resolve("../../CREDITS.md"))
        }
        val copyLicenses = tasks.register<CopyLicenseDocumentsTask>(
            "copyLicenses${variant.name.replaceFirstChar { it.uppercase() }}",
        ) {
            sourceDir.set(rootProject.projectDir.resolve("../../licenses"))
            appendixDir.set(rootProject.projectDir.resolve("../../licenses/china-appendix"))
        }
        variant.sources.assets?.addGeneratedSourceDirectory(
            copyPrivacyPolicies,
            CopyPrivacyPoliciesTask::outputDir,
        )
        variant.sources.assets?.addGeneratedSourceDirectory(
            copyThirdPartyNotices,
            CopyThirdPartyNoticesTask::outputDir,
        )
        variant.sources.assets?.addGeneratedSourceDirectory(
            copyLicenses,
            CopyLicenseDocumentsTask::outputDir,
        )
        if (variant.name.startsWith("chinaPiplPolicy") && variant.buildType == "debug") {
            variant.applicationId.set("com.siarheikuchuk.butil.chinapipl.debug")
        }
    }
}

kotlin {
    compilerOptions {
        jvmTarget.set(org.jetbrains.kotlin.gradle.dsl.JvmTarget.JVM_17)
    }
}

dependencies {
    coreLibraryDesugaring("com.android.tools:desugar_jdk_libs:2.1.5")
    val composeBom = platform("androidx.compose:compose-bom:2026.12.00")
    implementation(composeBom)
    implementation("androidx.compose.ui:ui")
    implementation("androidx.compose.ui:ui-tooling-preview")
    implementation("androidx.compose.material3:material3")
    implementation("androidx.compose.material:material-icons-core")
    implementation("androidx.activity:activity-compose:1.13.1")
    implementation("org.jetbrains.kotlinx:kotlinx-coroutines-android:1.11.0")
    implementation("org.brotli:dec:0.1.2")
    implementation("org.bouncycastle:bcprov-jdk18on:1.87")
    implementation("org.bouncycastle:bcpkix-jdk18on:1.87")
    implementation("androidx.documentfile:documentfile:1.1.0")
    implementation("androidx.core:core-ktx:1.20.0")
    implementation("commons-net:commons-net:3.13.0")
    implementation("org.conscrypt:conscrypt-android:2.10.0")
    implementation("com.hierynomus:sshj:0.50.0")
    implementation("org.slf4j:slf4j-nop:2.0.20")
    implementation("com.hierynomus:smbj:0.15.0")
    debugImplementation("androidx.compose.ui:ui-tooling")
    testImplementation("junit:junit:4.13.2")
    testImplementation("org.json:json:20240303")
    androidTestImplementation("androidx.test.ext:junit:1.3.0")
    androidTestImplementation("androidx.test:runner:1.7.0")
    androidTestImplementation("androidx.test:core:1.7.0")
}
