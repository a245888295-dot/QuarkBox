package com.quarkbox.app

import android.app.Application
import coil.ImageLoader
import coil.ImageLoaderFactory
import coil.disk.DiskCache
import coil.memory.MemoryCache
import com.quarkbox.app.data.AppStore
import com.quarkbox.app.data.BaiduClient
import com.quarkbox.app.data.LibraryScanner
import com.quarkbox.app.data.LocalStreamProxy
import com.quarkbox.app.data.MetadataService
import com.quarkbox.app.data.Netdisk115Client
import com.quarkbox.app.data.QuarkClient
import com.quarkbox.app.data.SharedRules
import okhttp3.OkHttpClient
import java.io.File
import java.util.concurrent.TimeUnit

class QuarkBoxApp : Application(), ImageLoaderFactory {

    lateinit var store: AppStore
        private set
    lateinit var quarkClient: QuarkClient
        private set
    lateinit var netdisk115Client: Netdisk115Client
        private set
    lateinit var baiduClient: BaiduClient
        private set
    lateinit var metadataService: MetadataService
        private set
    lateinit var scanner: LibraryScanner
        private set

    override fun onCreate() {
        super.onCreate()
        instance = this
        LocalStreamProxy.initCacheDir(cacheDir)
        SharedRules.init(this)
        store = AppStore(this)
        quarkClient = QuarkClient(store)
        netdisk115Client = Netdisk115Client(store)
        baiduClient = BaiduClient(store)
        metadataService = MetadataService(store)
        scanner = LibraryScanner(store, quarkClient, netdisk115Client, metadataService, baiduClient)
    }

    override fun newImageLoader(): ImageLoader {
        val posterHttp = OkHttpClient.Builder()
            .connectTimeout(12, TimeUnit.SECONDS)
            .readTimeout(20, TimeUnit.SECONDS)
            .addInterceptor { chain ->
                val req = chain.request()
                val url = req.url.toString()
                val b = req.newBuilder()
                    .header("User-Agent", QuarkClient.WEB_UA)
                when {
                    url.contains("douban") -> b.header("Referer", "https://movie.douban.com/")
                    url.contains("pipi.cn") || url.contains("meituan") -> b.header("Referer", "https://m.maoyan.com/")
                    url.contains("quark.cn") -> b.header("Referer", "https://pan.quark.cn/")
                }
                chain.proceed(b.build())
            }
            .build()

        return ImageLoader.Builder(this)
            .okHttpClient(posterHttp)
            .memoryCache {
                MemoryCache.Builder(this)
                    .maxSizePercent(0.25)
                    .build()
            }
            .diskCache {
                DiskCache.Builder()
                    .directory(File(cacheDir, "poster_cache"))
                    .maxSizeBytes(120L * 1024L * 1024L)
                    .build()
            }
            .crossfade(true)
            .build()
    }

    companion object {
        lateinit var instance: QuarkBoxApp
            private set
    }
}
