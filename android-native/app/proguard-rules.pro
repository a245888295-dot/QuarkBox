# Keep QuarkBox data & UI classes intact
-keep class com.quarkbox.app.** { *; }

# Media3 / ExoPlayer + Jellyfin FFmpeg Audio Extension
-keep class androidx.media3.** { *; }
-dontwarn androidx.media3.**
-keep class org.jellyfin.media3.** { *; }
-dontwarn org.jellyfin.media3.**

# OkHttp
-dontwarn okhttp3.**
-dontwarn okio.**
-dontwarn javax.annotation.**
-dontwarn org.conscrypt.**
-dontwarn org.bouncycastle.**
-dontwarn org.openjsse.**

# Coil
-dontwarn coil.**

# ZXing
-dontwarn com.google.zxing.**
