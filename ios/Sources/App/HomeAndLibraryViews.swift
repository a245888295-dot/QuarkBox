import SwiftUI
import QuarkBoxCore

struct HomeViewIOS: View {
    @EnvironmentObject var app: AppStateIOS
    @Environment(\.horizontalSizeClass) private var hSize
    @State private var heroIndex: Int = 0

    private var heroSlides: [MediaItem] {
        let rich = app.library.filter { $0.meta != nil && (!$0.cover.isEmpty || !$0.coverRemote.isEmpty) }
        let sorted = (rich.isEmpty ? app.library : rich).sorted { $0.displayRating > $1.displayRating }
        return Array(sorted.prefix(6))
    }

    private var continueItems: [(MediaItem, FileProgress)] {
        var out: [(MediaItem, FileProgress)] = []
        for it in app.library {
            if let ip = app.progressMap[it.id], !ip.lastFid.isEmpty,
               let fp = ip.files[ip.lastFid], fp.time > 15,
               fp.duration <= 0 || fp.time / fp.duration < 0.94 {
                out.append((it, fp))
            }
        }
        return out.sorted { $0.1.at > $1.1.at }
    }

    private var movies: [MediaItem] { app.library.filter { $0.kind != "tv" } }
    private var shows: [MediaItem] { app.library.filter { $0.kind == "tv" } }

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 24) {
                if app.isScanning {
                    scanBanner
                }

                if !app.isLoggedIn {
                    emptyOnboardingCard
                } else if app.library.isEmpty {
                    emptyLibraryCard
                } else {
                    if !heroSlides.isEmpty {
                        heroBanner
                    }

                    if !continueItems.isEmpty {
                        continueShelf
                    }

                    posterShelf(title: "最近入库", items: Array(app.library.prefix(16)))

                    if !movies.isEmpty {
                        posterShelf(title: "精选电影", items: Array(movies.sorted { $0.displayRating > $1.displayRating }.prefix(16)))
                    }
                    if !shows.isEmpty {
                        posterShelf(title: "热门剧集", items: Array(shows.sorted { $0.displayRating > $1.displayRating }.prefix(16)))
                    }
                }
            }
            .padding(.bottom, 32)
        }
        .background(CinemaTheme.bg.ignoresSafeArea())
        .navigationTitle("QuarkBox")
        .navigationBarTitleDisplayMode(.inline)
        .toolbar {
            ToolbarItem(placement: .navigationBarTrailing) {
                HStack(spacing: 12) {
                    if app.isLoggedIn {
                        Button { app.startScan() } label: {
                            Image(systemName: app.isScanning ? "arrow.triangle.2.circlepath.circle.fill" : "arrow.clockwise")
                                .foregroundColor(CinemaTheme.amber)
                        }
                    } else {
                        Button("登录网盘") {
                            app.loginInitialProvider = "quark"
                            app.showLoginSheet = true
                        }
                        .font(.system(size: 14, weight: .bold))
                        .foregroundColor(CinemaTheme.amber)
                    }
                }
            }
        }
    }

    private var scanBanner: some View {
        HStack(spacing: 12) {
            ProgressView().tint(CinemaTheme.amber)
            VStack(alignment: .leading, spacing: 2) {
                Text(app.scanProgress.phase.isEmpty ? "正在同步网盘…" : app.scanProgress.phase)
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundColor(CinemaTheme.ivory)
                if !app.scanProgress.detail.isEmpty {
                    Text(app.scanProgress.detail)
                        .font(.system(size: 11.5))
                        .foregroundColor(CinemaTheme.muted)
                        .lineLimit(1)
                }
            }
            Spacer()
            Button("取消") { app.cancelScan() }
                .font(.system(size: 12.5, weight: .semibold))
                .foregroundColor(CinemaTheme.danger)
        }
        .padding(14)
        .background(CinemaTheme.surfaceElevated)
        .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).stroke(CinemaTheme.amber.opacity(0.4), lineWidth: 1))
        .padding(.horizontal, 16)
    }

    private var heroBanner: some View {
        let slides = heroSlides
        let isPad = hSize == .regular

        return TabView(selection: $heroIndex) {
            ForEach(Array(slides.enumerated()), id: \.element.id) { idx, slide in
                ZStack(alignment: .bottomLeading) {
                    PosterImageView(item: slide, store: app.store, cornerRadius: 0)
                        .frame(maxWidth: .infinity, maxHeight: .infinity)
                        .blur(radius: 16)
                        .scaleEffect(1.08)

                    LinearGradient(
                        colors: [CinemaTheme.bg.opacity(0.25), CinemaTheme.bg.opacity(0.75), CinemaTheme.bg],
                        startPoint: .top,
                        endPoint: .bottom
                    )

                    HStack(alignment: .bottom, spacing: 18) {
                        if isPad {
                            PosterImageView(item: slide, store: app.store, cornerRadius: 14)
                                .frame(width: 150, height: 222)
                                .shadow(color: .black.opacity(0.55), radius: 16, y: 8)
                        }
                        VStack(alignment: .leading, spacing: 8) {
                            HStack(spacing: 6) {
                                if slide.displayRating > 0.1 {
                                    Text("★ \(String(format: "%.1f", slide.displayRating))")
                                        .font(.system(size: 11.5, weight: .bold))
                                        .foregroundColor(CinemaTheme.bg)
                                        .padding(.horizontal, 8)
                                        .padding(.vertical, 3)
                                        .background(CinemaTheme.amber)
                                        .clipShape(Capsule())
                                }
                                if slide.hasMultipleProviders {
                                    heroChip("夸克 · 115 双源", accent: true)
                                } else if slide.has115 {
                                    heroChip("115 网盘", accent: false)
                                }
                                if let yr = slide.displayYear { heroChip("\(yr)", accent: false) }
                                if slide.kind == "tv" && slide.distinctEpisodeCount > 1 {
                                    heroChip("全 \(slide.distinctEpisodeCount) 集", accent: false)
                                }
                            }
                            Text(slide.displayTitle)
                                .font(.system(size: isPad ? 30 : 24, weight: .bold))
                                .foregroundColor(CinemaTheme.ivory)
                                .lineLimit(2)

                            if let intro = slide.meta?.intro, !intro.isEmpty {
                                Text(intro)
                                    .font(.system(size: 13))
                                    .foregroundColor(CinemaTheme.text.opacity(0.85))
                                    .lineLimit(2)
                            }

                            HStack(spacing: 10) {
                                Button { app.play(item: slide) } label: {
                                    Label("立即播放", systemImage: "play.fill")
                                        .font(.system(size: 14, weight: .bold))
                                        .foregroundColor(CinemaTheme.bg)
                                        .padding(.horizontal, 18)
                                        .padding(.vertical, 10)
                                        .background(CinemaTheme.amber)
                                        .clipShape(Capsule())
                                }
                                NavigationLink(destination: DetailViewIOS(itemId: slide.id)) {
                                    Text("影片详情")
                                        .font(.system(size: 14, weight: .semibold))
                                        .foregroundColor(CinemaTheme.ivory)
                                        .padding(.horizontal, 16)
                                        .padding(.vertical, 10)
                                        .background(Color.white.opacity(0.14))
                                        .clipShape(Capsule())
                                }
                            }
                            .padding(.top, 4)
                        }
                        Spacer(minLength: 0)
                        if !isPad {
                            PosterImageView(item: slide, store: app.store, cornerRadius: 10)
                                .frame(width: 92, height: 136)
                                .shadow(color: .black.opacity(0.5), radius: 10, y: 4)
                        }
                    }
                    .padding(18)
                }
                .tag(idx)
            }
        }
        .tabViewStyle(.page(indexDisplayMode: .automatic))
        .frame(height: isPad ? 330 : 275)
        .clipShape(RoundedRectangle(cornerRadius: 18, style: .continuous))
        .overlay(RoundedRectangle(cornerRadius: 18, style: .continuous).stroke(CinemaTheme.line, lineWidth: 1))
        .padding(.horizontal, 16)
        .padding(.top, 8)
    }

    private func heroChip(_ text: String, accent: Bool) -> some View {
        Text(text)
            .font(.system(size: 11, weight: .semibold))
            .foregroundColor(accent ? CinemaTheme.amberBright : CinemaTheme.text)
            .padding(.horizontal, 8)
            .padding(.vertical, 3)
            .background(accent ? CinemaTheme.amberSoft : Color.white.opacity(0.12))
            .clipShape(Capsule())
    }

    private var continueShelf: some View {
        VStack(alignment: .leading, spacing: 12) {
            Text("继续观看")
                .font(.system(size: 19, weight: .bold))
                .foregroundColor(CinemaTheme.ivory)
                .padding(.horizontal, 16)

            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 14) {
                    ForEach(continueItems, id: \.0.id) { item, fp in
                        let pct = fp.duration > 0 ? max(0.03, min(1.0, fp.time / fp.duration)) : 0.1
                        Button { app.play(item: item) } label: {
                            HStack(spacing: 12) {
                                PosterImageView(item: item, store: app.store, cornerRadius: 8)
                                    .frame(width: 62, height: 90)
                                VStack(alignment: .leading, spacing: 6) {
                                    Text(item.displayTitle)
                                        .font(.system(size: 14.5, weight: .bold))
                                        .foregroundColor(CinemaTheme.ivory)
                                        .lineLimit(1)
                                    Text("已看 \(JsonHelper.formatTime(fp.time))")
                                        .font(.system(size: 12))
                                        .foregroundColor(CinemaTheme.muted)
                                    GeometryReader { g in
                                        ZStack(alignment: .leading) {
                                            Capsule().fill(Color.white.opacity(0.15))
                                            Capsule().fill(CinemaTheme.amber).frame(width: g.size.width * pct)
                                        }
                                    }
                                    .frame(height: 4)
                                }
                                .frame(width: 150, alignment: .leading)
                            }
                            .padding(10)
                            .background(CinemaTheme.surfaceElevated)
                            .clipShape(RoundedRectangle(cornerRadius: 14, style: .continuous))
                            .overlay(RoundedRectangle(cornerRadius: 14, style: .continuous).stroke(CinemaTheme.line, lineWidth: 1))
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 16)
            }
        }
    }

    private func posterShelf(title: String, items: [MediaItem]) -> some View {
        VStack(alignment: .leading, spacing: 12) {
            Text(title)
                .font(.system(size: 19, weight: .bold))
                .foregroundColor(CinemaTheme.ivory)
                .padding(.horizontal, 16)

            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 12) {
                    ForEach(items) { item in
                        NavigationLink(destination: DetailViewIOS(itemId: item.id)) {
                            PosterCardIOS(item: item, store: app.store, width: hSize == .regular ? 148 : 118)
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 16)
            }
        }
    }

    private var emptyOnboardingCard: some View {
        VStack(spacing: 16) {
            Image(systemName: "film.stack.fill")
                .font(.system(size: 46))
                .foregroundColor(CinemaTheme.amber)
            Text("欢迎来到 QuarkBox 私人影院")
                .font(.system(size: 20, weight: .bold))
                .foregroundColor(CinemaTheme.ivory)
            Text("直连个人夸克网盘与 115 网盘，自动双云合片、豆瓣/猫眼智能刮削、内置多线程原画加速，零服务器零隐私外传。")
                .font(.system(size: 13.5))
                .foregroundColor(CinemaTheme.muted)
                .multilineTextAlignment(.center)
                .padding(.horizontal, 20)
            HStack(spacing: 12) {
                Button("连接夸克网盘") {
                    app.loginInitialProvider = "quark"
                    app.showLoginSheet = true
                }
                .font(.system(size: 14, weight: .bold))
                .foregroundColor(CinemaTheme.bg)
                .padding(.horizontal, 18)
                .padding(.vertical, 11)
                .background(CinemaTheme.amber)
                .clipShape(Capsule())

                Button("连接 115 网盘") {
                    app.loginInitialProvider = "115"
                    app.showLoginSheet = true
                }
                .font(.system(size: 14, weight: .semibold))
                .foregroundColor(CinemaTheme.amberBright)
                .padding(.horizontal, 18)
                .padding(.vertical, 11)
                .background(CinemaTheme.amberSoft)
                .clipShape(Capsule())
            }
        }
        .frame(maxWidth: .infinity)
        .padding(.vertical, 48)
        .background(CinemaTheme.surface)
        .clipShape(RoundedRectangle(cornerRadius: 20, style: .continuous))
        .padding(16)
    }

    private var emptyLibraryCard: some View {
        VStack(spacing: 14) {
            Image(systemName: "folder.badge.plus")
                .font(.system(size: 40))
                .foregroundColor(CinemaTheme.amber)
            Text("网盘已连接，开始扫描影视库")
                .font(.system(size: 18, weight: .bold))
                .foregroundColor(CinemaTheme.ivory)
            HStack(spacing: 12) {
                Button("立即同步全部片库") { app.startScan() }
                    .font(.system(size: 14, weight: .bold))
                    .foregroundColor(CinemaTheme.bg)
                    .padding(.horizontal, 18)
                    .padding(.vertical, 10)
                    .background(CinemaTheme.amber)
                    .clipShape(Capsule())
                Button("勾选网盘目录") { app.activeTab = .cloud }
                    .font(.system(size: 14, weight: .semibold))
                    .foregroundColor(CinemaTheme.ivory)
                    .padding(.horizontal, 16)
                    .padding(.vertical, 10)
                    .background(Color.white.opacity(0.12))
                    .clipShape(Capsule())
            }
        }
        .frame(maxWidth: .infinity)
        .padding(.vertical, 40)
        .background(CinemaTheme.surface)
        .clipShape(RoundedRectangle(cornerRadius: 20, style: .continuous))
        .padding(16)
    }
}

struct PosterCardIOS: View {
    let item: MediaItem
    let store: AppStore
    var width: CGFloat = 118

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            ZStack {
                PosterImageView(item: item, store: store, cornerRadius: 11)
                    .frame(width: width, height: width * 1.48)

                VStack {
                    HStack {
                        if !item.primaryQuality.resolution.isEmpty {
                            Text(item.primaryQuality.resolution)
                                .font(.system(size: 9, weight: .bold))
                                .foregroundColor(item.primaryQuality.resolution == "4K" ? CinemaTheme.bg : CinemaTheme.ivory)
                                .padding(.horizontal, 5)
                                .padding(.vertical, 2)
                                .background(item.primaryQuality.resolution == "4K" ? CinemaTheme.amber : Color.black.opacity(0.7))
                                .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
                        }
                        Spacer()
                        if item.displayRating > 0.1 {
                            Text(String(format: "%.1f", item.displayRating))
                                .font(.system(size: 9.5, weight: .bold))
                                .foregroundColor(CinemaTheme.amberBright)
                                .padding(.horizontal, 5)
                                .padding(.vertical, 2)
                                .background(Color.black.opacity(0.75))
                                .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
                        }
                    }
                    .padding(6)
                    Spacer()
                    HStack {
                        if item.kind == "tv" && item.distinctEpisodeCount > 1 {
                            Text("全\(item.distinctEpisodeCount)集")
                                .font(.system(size: 9, weight: .semibold))
                                .foregroundColor(CinemaTheme.ivory)
                                .padding(.horizontal, 5)
                                .padding(.vertical, 2)
                                .background(Color.black.opacity(0.75))
                                .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
                        }
                        Spacer()
                        if !item.providerBadgeLabel.isEmpty {
                            Text(item.providerBadgeLabel)
                                .font(.system(size: 8.5, weight: .bold))
                                .foregroundColor(item.hasMultipleProviders ? CinemaTheme.amberBright : Color(hex: 0x93C5FD))
                                .padding(.horizontal, 5)
                                .padding(.vertical, 2)
                                .background(Color.black.opacity(0.8))
                                .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
                        }
                    }
                    .padding(6)
                }
            }
            .frame(width: width, height: width * 1.48)
            .overlay(RoundedRectangle(cornerRadius: 11, style: .continuous).stroke(CinemaTheme.line, lineWidth: 1))

            Text(item.displayTitle)
                .font(.system(size: 13, weight: .semibold))
                .foregroundColor(CinemaTheme.ivory)
                .lineLimit(1)
                .frame(width: width, alignment: .leading)

            HStack(spacing: 4) {
                if let yr = item.displayYear { Text("\(yr)") }
                if item.kind == "tv" { Text("· 剧集") }
                if item.hasMultipleProviders {
                    Text("· 双源").foregroundColor(CinemaTheme.amber)
                }
            }
            .font(.system(size: 10.5))
            .foregroundColor(CinemaTheme.muted)
            .lineLimit(1)
        }
    }
}

struct LibraryViewIOS: View {
    @EnvironmentObject var app: AppStateIOS
    @Environment(\.horizontalSizeClass) private var hSize
    @State private var query: String = ""
    @State private var filter: String = "all" // all | movie | tv
    @State private var sortBy: String = "added" // added | rating | year
    @State private var groupCollections: Bool = true

    private var filtered: [MediaItem] {
        var list = app.library
        if filter == "movie" { list = list.filter { $0.kind != "tv" } }
        else if filter == "tv" { list = list.filter { $0.kind == "tv" } }
        let q = query.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if !q.isEmpty {
            list = list.filter {
                $0.displayTitle.lowercased().contains(q)
                || $0.rawTitle.lowercased().contains(q)
                || $0.altTitle.lowercased().contains(q)
                || ($0.meta?.genres.joined(separator: " ").lowercased().contains(q) ?? false)
            }
        }
        switch sortBy {
        case "rating": list.sort { $0.displayRating > $1.displayRating }
        case "year": list.sort { ($0.displayYear ?? 0) > ($1.displayYear ?? 0) }
        default: list.sort { $0.addedAt > $1.addedAt }
        }
        return list
    }

    private var displayEntries: [LibraryDisplayEntry] {
        let enableCols = groupCollections && filter != "tv" && query.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        return MediaParser.buildLibraryDisplayEntries(filtered, groupMovieCollections: enableCols)
    }

    var body: some View {
        let colsCount = hSize == .regular ? 5 : 3
        let cols = Array(repeating: GridItem(.flexible(), spacing: 12), count: colsCount)

        ScrollView {
            VStack(alignment: .leading, spacing: 14) {
                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 8) {
                        filterPill("全部 (\(app.library.count))", active: filter == "all") { filter = "all" }
                        filterPill("电影", active: filter == "movie") { filter = "movie" }
                        filterPill("剧集", active: filter == "tv") { filter = "tv" }
                        if filter != "tv" && query.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                            filterPill(groupCollections ? "合集：开" : "合集：关", active: groupCollections) {
                                withAnimation(.easeOut(duration: 0.18)) { groupCollections.toggle() }
                            }
                        }
                        Divider().frame(height: 18)
                        filterPill("最新入库", active: sortBy == "added") { sortBy = "added" }
                        filterPill("豆瓣高分", active: sortBy == "rating") { sortBy = "rating" }
                        filterPill("按年份", active: sortBy == "year") { sortBy = "year" }
                    }
                    .padding(.horizontal, 16)
                }

                LazyVGrid(columns: cols, spacing: 16) {
                    ForEach(displayEntries) { entry in
                        if let col = entry.collection {
                            NavigationLink(destination: CollectionDetailViewIOS(collection: col)) {
                                CollectionCardIOS(collection: col, store: app.store, width: hSize == .regular ? 142 : 108)
                            }
                            .buttonStyle(.plain)
                        } else if let item = entry.item {
                            NavigationLink(destination: DetailViewIOS(itemId: item.id)) {
                                PosterCardIOS(item: item, store: app.store, width: hSize == .regular ? 142 : 108)
                            }
                            .buttonStyle(.plain)
                        }
                    }
                }
                .padding(.horizontal, 16)
                .padding(.bottom, 28)
            }
            .padding(.top, 8)
        }
        .scrollDismissesKeyboard(.interactively)
        .background(CinemaTheme.bg.ignoresSafeArea())
        .navigationTitle("全部片库")
        .searchable(text: $query, prompt: "搜索片名、原名或类型…")
    }

    private func filterPill(_ title: String, active: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(title)
                .font(.system(size: 12.5, weight: active ? .bold : .medium))
                .foregroundColor(active ? CinemaTheme.bg : CinemaTheme.text)
                .padding(.horizontal, 12)
                .padding(.vertical, 6)
                .background(active ? CinemaTheme.amber : CinemaTheme.surfaceElevated)
                .clipShape(Capsule())
        }
        .buttonStyle(.plain)
    }
}

struct CollectionCardIOS: View {
    let collection: MovieCollection
    let store: AppStore
    var width: CGFloat = 112

    var body: some View {
        VStack(alignment: .leading, spacing: 6) {
            VStack(spacing: 2) {
                RoundedRectangle(cornerRadius: 4, style: .continuous)
                    .fill(CinemaTheme.amber.opacity(0.28))
                    .frame(width: width * 0.82, height: 3.5)
                RoundedRectangle(cornerRadius: 4, style: .continuous)
                    .fill(CinemaTheme.amber.opacity(0.5))
                    .frame(width: width * 0.91, height: 3.5)
                ZStack {
                    if let cover = collection.coverItem {
                        PosterImageView(item: cover, store: store, cornerRadius: 11)
                            .frame(width: width, height: width * 1.48)
                    } else {
                        RoundedRectangle(cornerRadius: 11, style: .continuous)
                            .fill(CinemaTheme.surfaceElevated)
                            .frame(width: width, height: width * 1.48)
                    }
                    VStack {
                        HStack {
                            Text("合集·\(collection.items.count)部")
                                .font(.system(size: 9, weight: .bold))
                                .foregroundColor(CinemaTheme.bg)
                                .padding(.horizontal, 5)
                                .padding(.vertical, 2)
                                .background(CinemaTheme.amber)
                                .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
                            Spacer()
                            if collection.bestRating > 0.1 {
                                Text(String(format: "%.1f", collection.bestRating))
                                    .font(.system(size: 9.5, weight: .bold))
                                    .foregroundColor(CinemaTheme.amberBright)
                                    .padding(.horizontal, 5)
                                    .padding(.vertical, 2)
                                    .background(Color.black.opacity(0.75))
                                    .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
                            }
                        }
                        .padding(6)
                        Spacer()
                    }
                }
                .frame(width: width, height: width * 1.48)
                .overlay(RoundedRectangle(cornerRadius: 11, style: .continuous).stroke(CinemaTheme.amber.opacity(0.55), lineWidth: 1.1))
            }

            Text(collection.title)
                .font(.system(size: 13, weight: .semibold))
                .foregroundColor(CinemaTheme.ivory)
                .lineLimit(1)
                .frame(width: width, alignment: .leading)

            Text(collection.yearSpan)
                .font(.system(size: 10.5))
                .foregroundColor(CinemaTheme.amber)
                .lineLimit(1)
        }
    }
}

struct CollectionDetailViewIOS: View {
    @EnvironmentObject var app: AppStateIOS
    @Environment(\.horizontalSizeClass) private var hSize
    let collection: MovieCollection

    var body: some View {
        let colsCount = hSize == .regular ? 5 : 3
        let cols = Array(repeating: GridItem(.flexible(), spacing: 12), count: colsCount)

        ScrollView {
            VStack(alignment: .leading, spacing: 16) {
                HStack {
                    VStack(alignment: .leading, spacing: 4) {
                        Text(collection.title)
                            .font(.system(size: 22, weight: .bold))
                            .foregroundColor(CinemaTheme.ivory)
                        Text("电影系列合集 · \(collection.yearSpan)")
                            .font(.system(size: 12.5, weight: .semibold))
                            .foregroundColor(CinemaTheme.amberBright)
                    }
                    Spacer()
                    if let first = collection.items.first {
                        Button { app.play(item: first) } label: {
                            Label("播第 1 部", systemImage: "play.fill")
                                .font(.system(size: 13, weight: .bold))
                                .foregroundColor(CinemaTheme.bg)
                                .padding(.horizontal, 14)
                                .padding(.vertical, 8)
                                .background(CinemaTheme.amber)
                                .clipShape(Capsule())
                        }
                    }
                }
                .padding(.horizontal, 16)
                .padding(.top, 10)

                LazyVGrid(columns: cols, spacing: 16) {
                    ForEach(collection.items) { movie in
                        NavigationLink(destination: DetailViewIOS(itemId: movie.id)) {
                            PosterCardIOS(item: movie, store: app.store, width: hSize == .regular ? 142 : 108)
                        }
                        .buttonStyle(.plain)
                    }
                }
                .padding(.horizontal, 16)
                .padding(.bottom, 28)
            }
        }
        .background(CinemaTheme.bg.ignoresSafeArea())
        .navigationTitle(collection.title)
        .navigationBarTitleDisplayMode(.inline)
    }
}

struct DetailViewIOS: View {
    @EnvironmentObject var app: AppStateIOS
    let itemId: String

    @State private var selectedProvider: String = "all"
    @State private var selectedSeason: Int = 1
    @State private var showRematch: Bool = false
    @State private var showExternalPicker: Bool = false
    @State private var externalTargetFile: MediaFile?

    private var item: MediaItem? {
        app.library.first(where: { $0.id == itemId })
    }

    var body: some View {
        Group {
            if let item = item {
                detailBody(item: item)
            } else {
                Text("影片不存在").foregroundColor(CinemaTheme.muted)
            }
        }
        .background(CinemaTheme.bg.ignoresSafeArea())
        .navigationBarTitleDisplayMode(.inline)
    }

    @ViewBuilder
    private func detailBody(item: MediaItem) -> some View {
        let displayFiles = item.displayFiles(providerFilter: selectedProvider)
        let seasons = Array(Set(displayFiles.map { $0.season ?? 1 })).sorted()
        let activeSeason = seasons.contains(selectedSeason) ? selectedSeason : (seasons.first ?? 1)
        let seasonFiles = item.kind == "tv" ? displayFiles.filter { ($0.season ?? 1) == activeSeason } : displayFiles

        ScrollView {
            VStack(alignment: .leading, spacing: 18) {
                // Header card
                HStack(alignment: .top, spacing: 16) {
                    PosterImageView(item: item, store: app.store, cornerRadius: 14)
                        .frame(width: 126, height: 186)
                        .shadow(color: .black.opacity(0.55), radius: 14, y: 6)

                    VStack(alignment: .leading, spacing: 8) {
                        Text(item.displayTitle)
                            .font(.system(size: 22, weight: .bold))
                            .foregroundColor(CinemaTheme.ivory)

                        if let orig = item.meta?.originalTitle, !orig.isEmpty, orig != item.displayTitle {
                            Text(orig)
                                .font(.system(size: 13))
                                .foregroundColor(CinemaTheme.muted)
                        }

                        FlowBadgesIOS(tags: buildBadges(item))

                        if let dirs = item.meta?.directors, !dirs.isEmpty {
                            Text("导演：\(dirs.prefix(3).joined(separator: " / "))")
                                .font(.system(size: 12.5))
                                .foregroundColor(CinemaTheme.text)
                                .lineLimit(2)
                        }
                    }
                    Spacer(minLength: 0)
                }
                .padding(.horizontal, 16)
                .padding(.top, 10)

                // Action buttons
                HStack(spacing: 10) {
                    Button { app.play(item: item) } label: {
                        Label("立即播放", systemImage: "play.fill")
                            .font(.system(size: 15, weight: .bold))
                            .foregroundColor(CinemaTheme.bg)
                            .frame(maxWidth: .infinity)
                            .padding(.vertical, 12)
                            .background(CinemaTheme.amber)
                            .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                    }
                    Button {
                        externalTargetFile = item.defaultFile
                        showExternalPicker = true
                    } label: {
                        Label("外部播放器", systemImage: "arrow.up.forward.app")
                            .font(.system(size: 14, weight: .semibold))
                            .foregroundColor(CinemaTheme.amberBright)
                            .padding(.horizontal, 14)
                            .padding(.vertical, 12)
                            .background(CinemaTheme.surfaceElevated)
                            .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                            .overlay(RoundedRectangle(cornerRadius: 12, style: .continuous).stroke(CinemaTheme.amber.opacity(0.45), lineWidth: 1))
                    }
                }
                .padding(.horizontal, 16)

                if let intro = item.meta?.intro, !intro.isEmpty {
                    VStack(alignment: .leading, spacing: 6) {
                        Text("剧情简介")
                            .font(.system(size: 16, weight: .bold))
                            .foregroundColor(CinemaTheme.ivory)
                        Text(intro)
                            .font(.system(size: 13.5))
                            .foregroundColor(CinemaTheme.text)
                            .lineSpacing(4)
                    }
                    .padding(.horizontal, 16)
                }

                // Dual-cloud provider switcher (when merged Quark + 115)
                if item.hasMultipleProviders {
                    ScrollView(.horizontal, showsIndicators: false) {
                        HStack(spacing: 8) {
                            ForEach([
                                ("all", item.kind == "tv" ? "自动最优" : "全部片源 (\(item.files.count))"),
                                ("quark", "夸克网盘"),
                                ("115", "115 网盘")
                            ], id: \.0) { code, lbl in
                                Button {
                                    withAnimation(.easeOut(duration: 0.18)) { selectedProvider = code }
                                } label: {
                                    Text(lbl)
                                        .font(.system(size: 13, weight: selectedProvider == code ? .bold : .medium))
                                        .foregroundColor(selectedProvider == code ? CinemaTheme.bg : CinemaTheme.text)
                                        .padding(.horizontal, 12)
                                        .padding(.vertical, 6)
                                        .background(selectedProvider == code ? CinemaTheme.amber : CinemaTheme.surfaceElevated)
                                        .clipShape(Capsule())
                                }
                                .buttonStyle(.plain)
                            }
                        }
                        .padding(.horizontal, 16)
                    }
                }

                // Episodes / Versions
                VStack(alignment: .leading, spacing: 10) {
                    HStack {
                        Text(item.kind == "tv" ? "选集播放" : (item.hasMultipleProviders ? "双网盘片源版本" : "视频版本"))
                            .font(.system(size: 17, weight: .bold))
                            .foregroundColor(CinemaTheme.ivory)
                        Spacer()
                        Text(item.kind == "tv" ? "共 \(item.distinctEpisodeCount) 集" : "\(seasonFiles.count) 个版本")
                            .font(.system(size: 12))
                            .foregroundColor(CinemaTheme.muted)
                    }
                    .padding(.horizontal, 16)

                    if item.kind == "tv" && seasons.count > 1 {
                        ScrollView(.horizontal, showsIndicators: false) {
                            HStack(spacing: 8) {
                                ForEach(seasons, id: \.self) { s in
                                    Button("第 \(s) 季") { selectedSeason = s }
                                        .font(.system(size: 12.5, weight: activeSeason == s ? .bold : .medium))
                                        .foregroundColor(activeSeason == s ? CinemaTheme.bg : CinemaTheme.text)
                                        .padding(.horizontal, 12)
                                        .padding(.vertical, 6)
                                        .background(activeSeason == s ? CinemaTheme.amber : CinemaTheme.surfaceElevated)
                                        .clipShape(Capsule())
                                }
                            }
                            .padding(.horizontal, 16)
                        }
                    }

                    if item.kind == "tv" {
                        let epCols = Array(repeating: GridItem(.flexible(), spacing: 10), count: 5)
                        LazyVGrid(columns: epCols, spacing: 10) {
                            ForEach(seasonFiles) { file in
                                let is115 = file.provider.lowercased() == "115"
                                Button { app.play(item: item, file: file) } label: {
                                    ZStack(alignment: .bottomTrailing) {
                                        Text(file.episode != nil ? "\(file.episode!)" : file.episodeLabel)
                                            .font(.system(size: 14.5, weight: .semibold))
                                            .foregroundColor(CinemaTheme.ivory)
                                            .frame(maxWidth: .infinity)
                                            .frame(height: 46)
                                            .background(CinemaTheme.surfaceElevated)
                                            .clipShape(RoundedRectangle(cornerRadius: 10, style: .continuous))
                                            .overlay(RoundedRectangle(cornerRadius: 10, style: .continuous).stroke(CinemaTheme.line, lineWidth: 1))
                                        if item.hasMultipleProviders {
                                            Text(is115 ? "115" : "夸")
                                                .font(.system(size: 8.5, weight: .bold))
                                                .foregroundColor(is115 ? Color(hex: 0x93C5FD) : CinemaTheme.amber)
                                                .padding(4)
                                        }
                                    }
                                }
                                .buttonStyle(.plain)
                            }
                        }
                        .padding(.horizontal, 16)
                    } else {
                        VStack(spacing: 10) {
                            ForEach(seasonFiles) { file in
                                let is115 = file.provider.lowercased() == "115"
                                HStack(spacing: 10) {
                                    Button { app.play(item: item, file: file) } label: {
                                        HStack(spacing: 10) {
                                            Image(systemName: "play.circle.fill")
                                                .font(.system(size: 24))
                                                .foregroundColor(is115 ? Color(hex: 0x60A5FA) : CinemaTheme.amber)
                                            VStack(alignment: .leading, spacing: 3) {
                                                HStack(spacing: 6) {
                                                    if item.hasMultipleProviders || is115 {
                                                        Text(is115 ? "115" : "夸克")
                                                            .font(.system(size: 10, weight: .bold))
                                                            .foregroundColor(is115 ? Color(hex: 0x93C5FD) : CinemaTheme.amberBright)
                                                            .padding(.horizontal, 6)
                                                            .padding(.vertical, 2)
                                                            .background(is115 ? Color(hex: 0x1E3A5F) : CinemaTheme.amberSoft)
                                                            .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
                                                    }
                                                    Text(file.name)
                                                        .font(.system(size: 13.5, weight: .medium))
                                                        .foregroundColor(CinemaTheme.ivory)
                                                        .lineLimit(2)
                                                }
                                                Text("\(file.quality.label.isEmpty ? file.ext.uppercased() : file.quality.label) · \(JsonHelper.formatBytes(file.size))")
                                                    .font(.system(size: 11.5))
                                                    .foregroundColor(CinemaTheme.muted)
                                            }
                                            Spacer()
                                        }
                                    }
                                    .buttonStyle(.plain)

                                    Button {
                                        externalTargetFile = file
                                        showExternalPicker = true
                                    } label: {
                                        Image(systemName: "arrow.up.forward.app")
                                            .foregroundColor(CinemaTheme.muted)
                                            .padding(8)
                                    }
                                }
                                .padding(12)
                                .background(CinemaTheme.surfaceElevated)
                                .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
                                .overlay(RoundedRectangle(cornerRadius: 12, style: .continuous).stroke(CinemaTheme.line, lineWidth: 1))
                            }
                        }
                        .padding(.horizontal, 16)
                    }
                }
            }
            .padding(.bottom, 36)
        }
        .toolbar {
            ToolbarItem(placement: .navigationBarTrailing) {
                Button("编辑/识别") { showRematch = true }
                    .font(.system(size: 13.5, weight: .semibold))
                    .foregroundColor(CinemaTheme.amberBright)
            }
        }
        .sheet(isPresented: $showRematch) {
            RematchSheetIOS(item: item).environmentObject(app)
        }
        .confirmationDialog("选择外部播放器（自动经本地加速代理直连）", isPresented: $showExternalPicker, titleVisibility: .visible) {
            ForEach(ExternalIOSPlayer.allCases) { player in
                Button(player.rawValue) {
                    if let f = externalTargetFile ?? item.defaultFile {
                        app.launchExternalPlayer(player, item: item, file: f)
                    }
                }
            }
            Button("取消", role: .cancel) {}
        }
    }

    private func buildBadges(_ item: MediaItem) -> [(String, Bool)] {
        var res: [(String, Bool)] = []
        if item.displayRating > 0.1 { res.append(("★ \(String(format: "%.1f", item.displayRating))", true)) }
        if item.hasMultipleProviders { res.append(("夸克 + 115 双源", true)) }
        else if item.has115 { res.append(("115 网盘", false)) }
        if item.manualLocked { res.append(("已锁定", false)) }
        if let yr = item.displayYear { res.append(("\(yr)", false)) }
        if !item.primaryQuality.label.isEmpty { res.append((item.primaryQuality.label, false)) }
        return res
    }
}

struct FlowBadgesIOS: View {
    let tags: [(String, Bool)]

    var body: some View {
        ScrollView(.horizontal, showsIndicators: false) {
            HStack(spacing: 6) {
                ForEach(Array(tags.enumerated()), id: \.offset) { _, tag in
                    Text(tag.0)
                        .font(.system(size: 11, weight: .bold))
                        .foregroundColor(tag.1 ? CinemaTheme.amberBright : CinemaTheme.text)
                        .padding(.horizontal, 8)
                        .padding(.vertical, 3)
                        .background(tag.1 ? CinemaTheme.amberSoft : CinemaTheme.surfaceElevated)
                        .clipShape(Capsule())
                }
            }
        }
    }
}

struct RematchSheetIOS: View {
    @EnvironmentObject var app: AppStateIOS
    @Environment(\.dismiss) private var dismiss
    let item: MediaItem

    @State private var query: String = ""
    @State private var kind: String = "movie"
    @State private var results: [MetaSearchResult] = []
    @State private var searching: Bool = false

    var body: some View {
        NavigationStack {
            VStack(spacing: 12) {
                HStack(spacing: 8) {
                    TextField("输入正确片名（仅改本地并锁定，绝不改网盘原名）", text: $query)
                        .textFieldStyle(.roundedBorder)
                        .submitLabel(.search)
                        .onSubmit {
                            UIApplication.shared.sendAction(#selector(UIResponder.resignFirstResponder), to: nil, from: nil, for: nil)
                            searchNow()
                        }
                    Button("搜索") { searchNow() }
                        .buttonStyle(.borderedProminent)
                        .tint(CinemaTheme.amber)
                }
                .padding(.horizontal, 16)

                HStack(spacing: 10) {
                    Picker("类型", selection: $kind) {
                        Text("电影").tag("movie")
                        Text("剧集").tag("tv")
                    }
                    .pickerStyle(.segmented)

                    Button("仅保存片名并锁定") {
                        var copy = item
                        copy.title = query.trimmingCharacters(in: .whitespacesAndNewlines)
                        copy.kind = kind
                        copy.manualLocked = true
                        app.updateItem(copy)
                        app.showToast("已锁定本地片名")
                        dismiss()
                    }
                    .font(.system(size: 12.5, weight: .semibold))
                    .foregroundColor(CinemaTheme.amberBright)
                }
                .padding(.horizontal, 16)

                if searching {
                    ProgressView("正在搜索豆瓣 / 猫眼…").tint(CinemaTheme.amber).padding()
                }
                List(results) { r in
                    Button {
                        Task {
                            var copy = item
                            copy.kind = kind
                            copy.manualLocked = true
                            await app.meta.applySearchResult(r, to: &copy)
                            app.updateItem(copy)
                            app.showToast("已更新并锁定元数据：\(copy.displayTitle)")
                            dismiss()
                        }
                    } label: {
                        HStack(spacing: 12) {
                            RemoteImageView(urlString: r.img, cornerRadius: 6)
                                .frame(width: 44, height: 64)
                            VStack(alignment: .leading, spacing: 4) {
                                Text(r.title).font(.system(size: 14.5, weight: .bold)).foregroundColor(CinemaTheme.ivory)
                                Text(resultSubtitle(r))
                                    .font(.system(size: 12))
                                    .foregroundColor(CinemaTheme.muted)
                                    .lineLimit(2)
                            }
                        }
                    }
                    .listRowBackground(CinemaTheme.surface)
                }
                .scrollContentBackground(.hidden)
            }
            .padding(.top, 12)
            .background(CinemaTheme.bg.ignoresSafeArea())
            .navigationTitle("编辑片名 / 手动识别")
            .navigationBarTitleDisplayMode(.inline)
            .toolbar {
                ToolbarItem(placement: .navigationBarLeading) {
                    Button("关闭") { dismiss() }
                }
            }
            .onAppear {
                query = item.displayTitle
                kind = item.kind
                searchNow()
            }
        }
    }

    private func resultSubtitle(_ r: MetaSearchResult) -> String {
        var parts: [String] = []
        if let yr = r.year { parts.append("\(yr)") }
        if r.rating > 0.1 { parts.append("★ \(String(format: "%.1f", r.rating))") }
        if !r.genres.isEmpty { parts.append(r.genres.prefix(3).joined(separator: " / ")) }
        if !r.originalTitle.isEmpty && r.originalTitle != r.title { parts.append(r.originalTitle) }
        return parts.isEmpty ? (r.isTv ? "剧集" : "电影") : parts.joined(separator: " · ")
    }

    private func searchNow() {
        let q = query.trimmingCharacters(in: .whitespacesAndNewlines)
        guard !q.isEmpty else { return }
        searching = true
        Task {
            results = await app.meta.search(query: q)
            searching = false
        }
    }
}
