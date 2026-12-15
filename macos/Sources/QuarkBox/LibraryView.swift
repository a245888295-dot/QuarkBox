import SwiftUI
import QuarkBoxCore

struct LibraryView: View {
    @EnvironmentObject var app: AppState

    enum KindFilter: String, CaseIterable {
        case all = "全部"
        case movie = "电影"
        case tv = "剧集"
    }

    enum SortMode: String, CaseIterable {
        case added = "最近收录"
        case rating = "豆瓣评分"
        case year = "发行年份"
        case title = "片名排序"
    }

    @State private var kindFilter: KindFilter = .all
    @State private var selectedGenre: String = "全部"
    @State private var sortMode: SortMode = .added
    @State private var searchText: String = ""
    @State private var groupCollections: Bool = true
    @State private var activeCollection: MovieCollection? = nil

    private var allGenres: [String] {
        var counts: [String: Int] = [:]
        for it in app.items {
            for g in it.meta?.genres ?? [] {
                counts[g, default: 0] += 1
            }
        }
        let sorted = counts.sorted { $0.value > $1.value }.map { $0.key }
        return ["全部"] + Array(sorted.prefix(12))
    }

    private var filteredItems: [MediaItem] {
        var list = app.items
        if kindFilter == .movie { list = list.filter { $0.kind == "movie" } }
        else if kindFilter == .tv { list = list.filter { $0.kind == "tv" } }

        if selectedGenre != "全部" {
            list = list.filter { ($0.meta?.genres ?? []).contains(selectedGenre) }
        }

        let q = searchText.trimmingCharacters(in: .whitespacesAndNewlines).lowercased()
        if !q.isEmpty {
            list = list.filter { it in
                it.displayTitle.lowercased().contains(q)
                    || it.title.lowercased().contains(q)
                    || (it.meta?.originalTitle.lowercased().contains(q) ?? false)
            }
        }

        switch sortMode {
        case .added: list.sort { $0.addedAt > $1.addedAt }
        case .rating: list.sort { $0.displayRating > $1.displayRating }
        case .year: list.sort { ($0.displayYear ?? 0) > ($1.displayYear ?? 0) }
        case .title: list.sort { $0.displayTitle.localizedCompare($1.displayTitle) == .orderedAscending }
        }
        return list
    }

    private var displayEntries: [LibraryDisplayEntry] {
        let enableCols = groupCollections && kindFilter != .tv && searchText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty
        return MediaParser.buildLibraryDisplayEntries(filteredItems, groupMovieCollections: enableCols)
    }

    private let columns = [GridItem(.adaptive(minimum: 158, maximum: 180), spacing: 20)]

    var body: some View {
        ScrollView(.vertical, showsIndicators: true) {
            if let col = activeCollection {
                VStack(alignment: .leading, spacing: 22) {
                    HStack(spacing: 12) {
                        Button {
                            withAnimation(.easeOut(duration: 0.2)) { activeCollection = nil }
                        } label: {
                            Label("返回片库", systemImage: "chevron.left")
                        }
                        .buttonStyle(GlassPillButtonStyle(active: false, compact: true))

                        Spacer()
                        if let first = col.items.first {
                            Button {
                                app.play(item: first)
                            } label: {
                                Label("从第 1 部开始播放", systemImage: "play.fill")
                            }
                            .buttonStyle(PrimaryAmberButtonStyle(compact: true))
                        }
                    }

                    VStack(alignment: .leading, spacing: 6) {
                        Text(col.title)
                            .font(.system(size: 28, weight: .bold))
                            .foregroundColor(CinemaTheme.ivory)
                        Text("电影系列合集 · \(col.yearSpan)")
                            .font(.system(size: 13.5, weight: .semibold))
                            .foregroundColor(CinemaTheme.amberBright)
                    }

                    LazyVGrid(columns: columns, alignment: .leading, spacing: 26) {
                        ForEach(col.items) { item in
                            PosterCard(item: item, store: app.store) {
                                app.openItem(item)
                            } onPlay: {
                                app.play(item: item)
                            }
                        }
                    }
                }
                .padding(.horizontal, 36)
                .padding(.top, 84)
                .padding(.bottom, 56)
            } else {
                VStack(alignment: .leading, spacing: 20) {
                    HStack(spacing: 14) {
                        Text("全部片库")
                            .font(.system(size: 26, weight: .bold))
                            .foregroundColor(CinemaTheme.ivory)
                        Text("\(filteredItems.count) 部")
                            .font(.system(size: 13, weight: .medium))
                            .foregroundColor(CinemaTheme.muted)
                            .padding(.horizontal, 10)
                            .padding(.vertical, 4)
                            .background(CinemaTheme.surface)
                            .clipShape(Capsule())

                        Spacer()

                        if kindFilter != .tv && searchText.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
                            Button(groupCollections ? "合集视图：开" : "合集视图：关") {
                                withAnimation(.easeOut(duration: 0.2)) { groupCollections.toggle() }
                            }
                            .buttonStyle(GlassPillButtonStyle(active: groupCollections, compact: true))
                        }

                        HStack(spacing: 6) {
                            Image(systemName: "magnifyingglass")
                                .foregroundColor(CinemaTheme.muted)
                                .font(.system(size: 13))
                            TextField("筛选片名…", text: $searchText)
                                .textFieldStyle(.plain)
                                .font(.system(size: 13))
                                .foregroundColor(CinemaTheme.text)
                                .frame(width: 170)
                        }
                        .padding(.horizontal, 12)
                        .padding(.vertical, 7)
                        .background(CinemaTheme.surface)
                        .clipShape(Capsule())
                        .overlay(Capsule().stroke(CinemaTheme.line, lineWidth: 1))

                        Picker("", selection: $sortMode) {
                            ForEach(SortMode.allCases, id: \.self) { m in
                                Text(m.rawValue).tag(m)
                            }
                        }
                        .pickerStyle(.menu)
                        .frame(width: 112)
                    }

                    // Type Tabs + Genre Chips
                    HStack(spacing: 10) {
                        ForEach(KindFilter.allCases, id: \.self) { k in
                            Button(k.rawValue) { kindFilter = k }
                                .buttonStyle(GlassPillButtonStyle(active: kindFilter == k, compact: true))
                        }
                        Divider().frame(height: 18).background(CinemaTheme.line)
                        ScrollView(.horizontal, showsIndicators: false) {
                            HStack(spacing: 8) {
                                ForEach(allGenres, id: \.self) { g in
                                    Button(g) { selectedGenre = g }
                                        .buttonStyle(GlassPillButtonStyle(active: selectedGenre == g, compact: true))
                                }
                            }
                        }
                    }

                    if displayEntries.isEmpty {
                        VStack(spacing: 12) {
                            Image(systemName: "film.stack")
                                .font(.system(size: 36))
                                .foregroundColor(CinemaTheme.muted2)
                            Text("没有符合条件的影视")
                                .font(.system(size: 15, weight: .medium))
                                .foregroundColor(CinemaTheme.muted)
                        }
                        .frame(maxWidth: .infinity)
                        .padding(.vertical, 90)
                    } else {
                        LazyVGrid(columns: columns, alignment: .leading, spacing: 26) {
                            ForEach(displayEntries) { entry in
                                if let col = entry.collection {
                                    CollectionCardMac(collection: col, store: app.store) {
                                        withAnimation(.easeOut(duration: 0.22)) { activeCollection = col }
                                    }
                                } else if let item = entry.item {
                                    PosterCard(item: item, store: app.store) {
                                        app.openItem(item)
                                    } onPlay: {
                                        app.play(item: item)
                                    }
                                }
                            }
                        }
                        .padding(.top, 4)
                    }
                }
                .padding(.horizontal, 36)
                .padding(.top, 84)
                .padding(.bottom, 56)
            }
        }
        .background(CinemaTheme.bg)
    }
}

struct CollectionCardMac: View {
    let collection: MovieCollection
    let store: AppStore
    let onOpen: () -> Void
    @State private var hovered = false

    var body: some View {
        Button(action: onOpen) {
            VStack(alignment: .leading, spacing: 8) {
                VStack(spacing: 2) {
                    RoundedRectangle(cornerRadius: 6, style: .continuous)
                        .fill(CinemaTheme.amber.opacity(0.26))
                        .frame(width: 132, height: 4)
                    RoundedRectangle(cornerRadius: 6, style: .continuous)
                        .fill(CinemaTheme.amber.opacity(0.48))
                        .frame(width: 146, height: 4)
                    ZStack(alignment: .topLeading) {
                        if let cover = collection.coverItem {
                            PosterImageView(item: cover, store: store, cornerRadius: 12)
                                .frame(width: 162, height: 242)
                        } else {
                            RoundedRectangle(cornerRadius: 12, style: .continuous)
                                .fill(CinemaTheme.surfaceElevated)
                                .frame(width: 162, height: 242)
                        }

                        HStack {
                            Text("合集 · \(collection.items.count)部")
                                .font(.system(size: 10.5, weight: .bold))
                                .foregroundColor(CinemaTheme.bg)
                                .padding(.horizontal, 7)
                                .padding(.vertical, 3)
                                .background(CinemaTheme.amber)
                                .clipShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
                            Spacer()
                            if collection.bestRating > 0.1 {
                                Text("★ \(String(format: "%.1f", collection.bestRating))")
                                    .font(.system(size: 10.5, weight: .bold))
                                    .foregroundColor(CinemaTheme.amberBright)
                                    .padding(.horizontal, 6)
                                    .padding(.vertical, 3)
                                    .background(Color.black.opacity(0.78))
                                    .clipShape(RoundedRectangle(cornerRadius: 6, style: .continuous))
                            }
                        }
                        .padding(8)
                    }
                    .frame(width: 162, height: 242)
                    .overlay(
                        RoundedRectangle(cornerRadius: 12, style: .continuous)
                            .stroke(hovered ? CinemaTheme.amberBright : CinemaTheme.amber.opacity(0.55), lineWidth: hovered ? 1.8 : 1.1)
                    )
                }

                Text(collection.title)
                    .font(.system(size: 13.5, weight: .bold))
                    .foregroundColor(hovered ? CinemaTheme.amberBright : CinemaTheme.ivory)
                    .lineLimit(1)
                    .frame(width: 162, alignment: .leading)

                Text(collection.yearSpan)
                    .font(.system(size: 11.5))
                    .foregroundColor(CinemaTheme.amber)
                    .lineLimit(1)
            }
            .scaleEffect(hovered ? 1.03 : 1.0)
            .offset(y: hovered ? -5 : 0)
            .animation(.easeOut(duration: 0.2), value: hovered)
        }
        .buttonStyle(.plain)
        .onHover { hovered = $0 }
    }
}
