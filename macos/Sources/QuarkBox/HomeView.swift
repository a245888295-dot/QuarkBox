import SwiftUI
import QuarkBoxCore

struct HomeView: View {
    @EnvironmentObject var app: AppState

    @State private var heroIndex: Int = 0
    private let heroTimer = Timer.publish(every: 7, on: .main, in: .common).autoconnect()

    private var heroSlides: [MediaItem] {
        let withMeta = app.items.filter { $0.meta != nil && (!$0.cover.isEmpty || !$0.coverRemote.isEmpty) }
        let sorted = (withMeta.isEmpty ? app.items : withMeta).sorted { $0.displayRating > $1.displayRating }
        return Array(sorted.prefix(5))
    }

    private var movies: [MediaItem] { app.items.filter { $0.kind == "movie" } }
    private var shows: [MediaItem] { app.items.filter { $0.kind == "tv" } }
    private var topRated: [MediaItem] { app.items.filter { $0.displayRating >= 7.5 }.sorted { $0.displayRating > $1.displayRating } }

    var body: some View {
        ScrollView(.vertical, showsIndicators: true) {
            if app.items.isEmpty {
                emptyOnboarding
            } else {
                VStack(alignment: .leading, spacing: 32) {
                    if !heroSlides.isEmpty {
                        heroBanner
                    }

                    let cw = app.continueWatching
                    if !cw.isEmpty {
                        continueWatchingShelf(entries: cw)
                    }

                    posterShelf(title: "最近收录", items: Array(app.items.prefix(18)))

                    if !topRated.isEmpty {
                        posterShelf(title: "高分必看", items: Array(topRated.prefix(18)))
                    }

                    if !movies.isEmpty {
                        posterShelf(title: "精选电影", items: Array(movies.prefix(18)))
                    }

                    if !shows.isEmpty {
                        posterShelf(title: "热门剧集", items: Array(shows.prefix(18)))
                    }
                }
                .padding(.bottom, 56)
            }
        }
        .background(CinemaTheme.bg)
        .onReceive(heroTimer) { _ in
            if heroSlides.count > 1 && app.playingSession == nil && app.selectedItem == nil {
                withAnimation(.easeInOut(duration: 0.5)) {
                    heroIndex = (heroIndex + 1) % heroSlides.count
                }
            }
        }
    }

    private var emptyOnboarding: some View {
        VStack(spacing: 18) {
            Spacer().frame(height: 110)
            BrandMarkView(size: 56)
            Text("片库还是空的")
                .font(.system(size: 24, weight: .bold))
                .foregroundColor(CinemaTheme.ivory)
            Text("选择你夸克网盘里存放电影或剧集的文件夹，QuarkBox 会自动整理海报、评分、分季与外挂字幕。")
                .font(.system(size: 14))
                .foregroundColor(CinemaTheme.muted)
                .multilineTextAlignment(.center)
                .frame(maxWidth: 440)
            HStack(spacing: 14) {
                Button {
                    app.showFolderPicker = true
                } label: {
                    Label("选择网盘文件夹", systemImage: "folder.badge.plus")
                }
                .buttonStyle(PrimaryAmberButtonStyle())

                Button {
                    app.startScan()
                } label: {
                    Label("扫描全部文件", systemImage: "arrow.triangle.2.circlepath")
                }
                .buttonStyle(GlassPillButtonStyle())
            }
            .padding(.top, 8)
            Spacer()
        }
        .frame(maxWidth: .infinity)
        .padding(40)
    }

    private var heroBanner: some View {
        let safeIdx = min(heroIndex, max(0, heroSlides.count - 1))
        let item = heroSlides[safeIdx]

        return ZStack(alignment: .bottomLeading) {
            GeometryReader { geo in
                PosterImageView(item: item, store: app.store, cornerRadius: 0)
                    .frame(width: geo.size.width, height: geo.size.height)
                    .blur(radius: 26)
                    .scaleEffect(1.08)
                    .opacity(0.45)
            }
            .clipped()

            LinearGradient(
                colors: [CinemaTheme.bg.opacity(0.15), CinemaTheme.bg.opacity(0.75), CinemaTheme.bg],
                startPoint: .top,
                endPoint: .bottom
            )
            LinearGradient(
                colors: [CinemaTheme.bg.opacity(0.92), CinemaTheme.bg.opacity(0.35), Color.clear],
                startPoint: .leading,
                endPoint: .trailing
            )

            HStack(alignment: .bottom, spacing: 32) {
                VStack(alignment: .leading, spacing: 14) {
                    HStack(spacing: 8) {
                        if item.displayRating > 0 {
                            Label(String(format: "%.1f", item.displayRating), systemImage: "star.fill")
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(Color(hex: 0x090A0F))
                                .padding(.horizontal, 9)
                                .padding(.vertical, 4)
                                .background(CinemaTheme.amber)
                                .clipShape(Capsule())
                        }
                        if let yr = item.displayYear {
                            chip("\(yr)")
                        }
                        if item.hasMultipleProviders {
                            chip("夸克 · 115 双源", highlight: true)
                        }
                        if !item.primaryQuality.label.isEmpty {
                            chip(item.primaryQuality.label, highlight: true)
                        }
                        chip(item.kind == "tv" ? "剧集 · \(item.distinctEpisodeCount)集" : "电影")
                    }

                    Text(item.displayTitle)
                        .font(.system(size: 38, weight: .bold))
                        .foregroundColor(CinemaTheme.ivory)
                        .lineLimit(2)

                    if let genres = item.meta?.genres, !genres.isEmpty {
                        Text(genres.prefix(4).joined(separator: "  ·  "))
                            .font(.system(size: 13.5, weight: .medium))
                            .foregroundColor(CinemaTheme.amber.opacity(0.9))
                    }

                    if let intro = item.meta?.intro, !intro.isEmpty {
                        Text(intro)
                            .font(.system(size: 14))
                            .foregroundColor(CinemaTheme.text.opacity(0.82))
                            .lineLimit(3)
                            .lineSpacing(4)
                            .frame(maxWidth: 560, alignment: .leading)
                    }

                    HStack(spacing: 12) {
                        Button {
                            app.play(item: item)
                        } label: {
                            Label("立即播放", systemImage: "play.fill")
                        }
                        .buttonStyle(PrimaryAmberButtonStyle())

                        Button {
                            app.openItem(item)
                        } label: {
                            Label("影片详情", systemImage: "info.circle")
                        }
                        .buttonStyle(GlassPillButtonStyle())
                    }
                    .padding(.top, 4)
                }

                Spacer()

                PosterImageView(item: item, store: app.store, cornerRadius: 14)
                    .frame(width: 170, height: 252)
                    .overlay(
                        RoundedRectangle(cornerRadius: 14, style: .continuous)
                            .stroke(Color.white.opacity(0.18), lineWidth: 1)
                    )
                    .shadow(color: Color.black.opacity(0.65), radius: 24, y: 12)
                    .onTapGesture { app.openItem(item) }
            }
            .padding(.horizontal, 36)
            .padding(.bottom, 34)
            .padding(.top, 92)
            .id("hero-\(item.id)")
            .transition(.opacity.combined(with: .offset(y: 12)))
            .animation(.easeOut(duration: 0.42), value: item.id)

            // Slide dots
            if heroSlides.count > 1 {
                HStack(spacing: 6) {
                    ForEach(0..<heroSlides.count, id: \.self) { idx in
                        Capsule()
                            .fill(idx == safeIdx ? CinemaTheme.amber : Color.white.opacity(0.3))
                            .frame(width: idx == safeIdx ? 22 : 7, height: 6)
                            .onTapGesture {
                                withAnimation(.easeInOut(duration: 0.25)) { heroIndex = idx }
                            }
                    }
                }
                .padding(.leading, 36)
                .padding(.bottom, 10)
            }
        }
        .frame(height: 430)
    }

    private func continueWatchingShelf(entries: [ContinueWatchingEntry]) -> some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("继续观看")
                .font(.system(size: 19, weight: .bold))
                .foregroundColor(CinemaTheme.ivory)
                .padding(.horizontal, 36)

            ScrollView(.horizontal, showsIndicators: false) {
                HStack(spacing: 16) {
                    ForEach(entries) { entry in
                        ContinueCard(item: entry.item, file: entry.file, progress: entry.progress, store: app.store) {
                            app.play(item: entry.item, file: entry.file)
                        }
                    }
                }
                .padding(.horizontal, 36)
            }
        }
    }

    private func posterShelf(title: String, items: [MediaItem]) -> some View {
        PosterShelfRow(title: title, items: items, store: app.store) {
            app.activeTab = .library
        } onOpen: { it in
            app.openItem(it)
        } onPlay: { it in
            app.play(item: it)
        }
    }

    private func chip(_ text: String, highlight: Bool = false) -> some View {
        Text(text)
            .font(.system(size: 11.5, weight: .semibold))
            .foregroundColor(highlight ? CinemaTheme.amber : CinemaTheme.text)
            .padding(.horizontal, 10)
            .padding(.vertical, 4)
            .background(highlight ? CinemaTheme.amberSoft : Color.white.opacity(0.1))
            .clipShape(Capsule())
    }
}

struct PosterShelfRow: View {
    let title: String
    let items: [MediaItem]
    let store: AppStore
    let onMore: () -> Void
    let onOpen: (MediaItem) -> Void
    let onPlay: (MediaItem) -> Void

    @State private var anchorIdx: Int = 0
    @State private var anchorID: String?

    private func scroll(by offset: Int, using proxy: ScrollViewProxy) {
        guard !items.isEmpty else { return }
        let last = items.count - 1
        let current = min(max(0, anchorIdx), last)
        let next = min(max(0, current + offset), last)
        let id = items[next].id
        anchorIdx = next
        anchorID = id
        withAnimation(.easeOut(duration: 0.28)) {
            proxy.scrollTo(id, anchor: .leading)
        }
    }

    var body: some View {
        ScrollViewReader { proxy in
            VStack(alignment: .leading, spacing: 14) {
                HStack(spacing: 8) {
                    Text(title)
                        .font(.system(size: 19, weight: .bold))
                        .foregroundColor(CinemaTheme.ivory)
                    Spacer()

                    if items.count > 4 {
                        Button {
                            scroll(by: -3, using: proxy)
                        } label: {
                            Image(systemName: "chevron.left")
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(CinemaTheme.muted)
                                .frame(width: 28, height: 28)
                                .background(CinemaTheme.surface)
                                .clipShape(Circle())
                        }
                        .buttonStyle(.plain)

                        Button {
                            scroll(by: 3, using: proxy)
                        } label: {
                            Image(systemName: "chevron.right")
                                .font(.system(size: 12, weight: .bold))
                                .foregroundColor(CinemaTheme.muted)
                                .frame(width: 28, height: 28)
                                .background(CinemaTheme.surface)
                                .clipShape(Circle())
                        }
                        .buttonStyle(.plain)
                    }

                    Button("查看全部 ›", action: onMore)
                        .buttonStyle(.plain)
                        .font(.system(size: 13, weight: .medium))
                        .foregroundColor(CinemaTheme.muted)
                        .padding(.leading, 6)
                }
                .padding(.horizontal, 36)

                ScrollView(.horizontal, showsIndicators: false) {
                    HStack(spacing: 18) {
                        ForEach(items) { item in
                            PosterCard(item: item, store: store) {
                                onOpen(item)
                            } onPlay: {
                                onPlay(item)
                            }
                            .id(item.id)
                        }
                    }
                    .padding(.horizontal, 36)
                    .padding(.vertical, 6)
                }
                .onChange(of: items.map(\.id)) { ids in
                    guard let anchorID else { return }
                    let index = ids.firstIndex(of: anchorID)
                    anchorIdx = index ?? 0
                    self.anchorID = index == nil ? ids.first : anchorID
                    if let id = self.anchorID {
                        proxy.scrollTo(id, anchor: .leading)
                    }
                }
            }
        }
    }
}

struct PosterCard: View {
    let item: MediaItem
    let store: AppStore
    let onOpen: () -> Void
    let onPlay: () -> Void

    @State private var hovering = false

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            ZStack {
                PosterImageView(item: item, store: store, cornerRadius: 0)
                    .frame(width: 158, height: 234)
                    .scaleEffect(hovering ? 1.08 : 1.0)
                    .animation(.easeOut(duration: 0.32), value: hovering)

                // Soft cinema bottom vignette
                VStack {
                    Spacer()
                    LinearGradient(
                        colors: [Color.clear, Color.black.opacity(0.75)],
                        startPoint: .top,
                        endPoint: .bottom
                    )
                    .frame(height: 68)
                }
                .allowsHitTesting(false)

                // Diagonal specular light sweep on hover
                LinearGradient(
                    colors: [Color.clear, Color.white.opacity(0.22), Color.clear],
                    startPoint: .leading,
                    endPoint: .trailing
                )
                .frame(width: 68, height: 340)
                .rotationEffect(.degrees(22))
                .offset(x: hovering ? 190 : -190)
                .opacity(hovering ? 1.0 : 0.0)
                .animation(.easeOut(duration: 0.55), value: hovering)
                .allowsHitTesting(false)

                // Top badges
                VStack {
                    HStack {
                        if !item.primaryQuality.resolution.isEmpty {
                            Text(item.primaryQuality.resolution)
                                .font(.system(size: 10, weight: .bold))
                                .foregroundColor(Color(hex: 0x090A0F))
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2)
                                .background(CinemaTheme.amber)
                                .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
                        }
                        Spacer()
                        if item.displayRating > 0 {
                            Text(String(format: "%.1f", item.displayRating))
                                .font(.system(size: 11, weight: .bold))
                                .foregroundColor(CinemaTheme.amber)
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2)
                                .background(Color.black.opacity(0.72))
                                .clipShape(RoundedRectangle(cornerRadius: 4, style: .continuous))
                        }
                    }
                    .padding(8)
                    Spacer()
                    if !item.providerBadgeLabel.isEmpty && !hovering {
                        HStack {
                            Spacer()
                            Text(item.providerBadgeLabel)
                                .font(.system(size: 9.5, weight: .bold))
                                .foregroundColor(item.hasMultipleProviders ? CinemaTheme.amber : Color(hex: 0x93C5FD))
                                .padding(.horizontal, 6)
                                .padding(.vertical, 2)
                                .background(Color.black.opacity(0.76))
                                .clipShape(RoundedRectangle(cornerRadius: 5, style: .continuous))
                                .overlay(
                                    RoundedRectangle(cornerRadius: 5, style: .continuous)
                                        .stroke(item.hasMultipleProviders ? CinemaTheme.amber.opacity(0.5) : Color(hex: 0x6382F6).opacity(0.5), lineWidth: 0.8)
                                )
                        }
                        .padding(8)
                        .transition(.opacity)
                    }
                }

                // Hover dim scrim + Spring Play FAB + Quick preview bar
                ZStack {
                    Color.black.opacity(hovering ? 0.36 : 0.0)
                    Button(action: onPlay) {
                        Image(systemName: "play.fill")
                            .font(.system(size: 20, weight: .bold))
                            .foregroundColor(Color(hex: 0x090A0F))
                            .frame(width: 50, height: 50)
                            .background(CinemaTheme.amber)
                            .clipShape(Circle())
                            .shadow(color: CinemaTheme.amber.opacity(0.55), radius: 14)
                    }
                    .buttonStyle(.plain)
                    .scaleEffect(hovering ? 1.0 : 0.72)
                    .opacity(hovering ? 1.0 : 0.0)

                    VStack {
                        Spacer()
                        Text(item.hasMultipleProviders ? "夸克 + 115 双源可选" : (item.kind == "tv" ? "全 \(item.distinctEpisodeCount) 集 · 选集" : "点击查看详情"))
                            .font(.system(size: 10.5, weight: .semibold))
                            .foregroundColor(CinemaTheme.amber)
                            .lineLimit(1)
                            .padding(.horizontal, 8)
                            .padding(.vertical, 5)
                            .frame(maxWidth: .infinity)
                            .background(CinemaTheme.surface.opacity(0.88))
                            .clipShape(RoundedRectangle(cornerRadius: 7, style: .continuous))
                            .overlay(RoundedRectangle(cornerRadius: 7, style: .continuous).stroke(CinemaTheme.lineStrong, lineWidth: 0.8))
                            .padding(8)
                            .offset(y: hovering ? 0 : 14)
                            .opacity(hovering ? 1.0 : 0.0)
                    }
                    .allowsHitTesting(false)
                }
                .allowsHitTesting(hovering)
                .animation(.spring(response: 0.28, dampingFraction: 0.76), value: hovering)
            }
            .frame(width: 158, height: 234)
            .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .stroke(hovering ? CinemaTheme.amber.opacity(0.9) : CinemaTheme.line, lineWidth: hovering ? 1.5 : 1)
            )
            .shadow(color: hovering ? CinemaTheme.amber.opacity(0.28) : Color.black.opacity(0.35), radius: hovering ? 20 : 8, y: hovering ? 10 : 4)
            .offset(y: hovering ? -7 : 0)
            .scaleEffect(hovering ? 1.035 : 1.0)
            .animation(.spring(response: 0.28, dampingFraction: 0.76), value: hovering)

            Text(item.displayTitle)
                .font(.system(size: 13.5, weight: .semibold))
                .foregroundColor(hovering ? CinemaTheme.amber : CinemaTheme.ivory)
                .lineLimit(1)
                .frame(width: 158, alignment: .leading)
                .animation(.easeOut(duration: 0.18), value: hovering)

            HStack(spacing: 6) {
                if let yr = item.displayYear {
                    Text("\(yr)")
                }
                if item.kind == "tv" {
                    Text("· \(item.distinctEpisodeCount)集")
                } else if !item.subtitles.isEmpty {
                    Text("· 外挂字幕")
                }
                if item.hasMultipleProviders {
                    Text("· 双源")
                        .foregroundColor(CinemaTheme.amber)
                }
            }
            .font(.system(size: 11.5))
            .foregroundColor(CinemaTheme.muted)
        }
        .contentShape(Rectangle())
        .onHover { hovering = $0 }
        .onTapGesture(perform: onOpen)
    }
}

struct ContinueCard: View {
    let item: MediaItem
    let file: MediaFile
    let progress: FileProgress
    let store: AppStore
    let onPlay: () -> Void

    @State private var hovering = false

    private var pct: Double {
        guard progress.duration > 0 else { return 0 }
        return max(0.02, min(1.0, progress.time / progress.duration))
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            ZStack(alignment: .bottomLeading) {
                PosterImageView(item: item, store: store, cornerRadius: 0)
                    .frame(width: 264, height: 148)
                    .scaleEffect(hovering ? 1.07 : 1.0)
                    .animation(.easeOut(duration: 0.3), value: hovering)

                LinearGradient(
                    colors: [Color.clear, Color.black.opacity(0.84)],
                    startPoint: .center,
                    endPoint: .bottom
                )

                VStack(alignment: .leading, spacing: 6) {
                    HStack {
                        Text(item.kind == "tv" ? file.episodeLabel : "上次观看到 \(JsonHelper.formatTime(progress.time))")
                            .font(.system(size: 11.5, weight: .medium))
                            .foregroundColor(CinemaTheme.text)
                        Spacer()
                        Image(systemName: "play.circle.fill")
                            .font(.system(size: 26))
                            .foregroundColor(CinemaTheme.amber)
                            .scaleEffect(hovering ? 1.12 : 1.0)
                    }

                    GeometryReader { geo in
                        ZStack(alignment: .leading) {
                            Capsule().fill(Color.white.opacity(0.22))
                            Capsule().fill(CinemaTheme.amber)
                                .frame(width: geo.size.width * CGFloat(pct))
                        }
                    }
                    .frame(height: 3.5)
                }
                .padding(12)
            }
            .frame(width: 264, height: 148)
            .clipShape(RoundedRectangle(cornerRadius: 12, style: .continuous))
            .overlay(
                RoundedRectangle(cornerRadius: 12, style: .continuous)
                    .stroke(hovering ? CinemaTheme.amber.opacity(0.85) : CinemaTheme.line, lineWidth: hovering ? 1.4 : 1)
            )
            .shadow(color: hovering ? CinemaTheme.amber.opacity(0.22) : Color.black.opacity(0.3), radius: hovering ? 16 : 8, y: hovering ? 6 : 3)
            .offset(y: hovering ? -4 : 0)
            .scaleEffect(hovering ? 1.025 : 1.0)
            .animation(.spring(response: 0.26, dampingFraction: 0.78), value: hovering)

            Text(item.displayTitle)
                .font(.system(size: 13.5, weight: .semibold))
                .foregroundColor(hovering ? CinemaTheme.amber : CinemaTheme.ivory)
                .lineLimit(1)
                .frame(width: 264, alignment: .leading)
                .animation(.easeOut(duration: 0.18), value: hovering)
        }
        .contentShape(Rectangle())
        .onHover { hovering = $0 }
        .onTapGesture(perform: onPlay)
    }
}
