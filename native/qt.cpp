// SPDX-License-Identifier: GPL-3.0-only
#include "mpris.h"
// Minimal Qt / desktop ABI for the managed application. Never expose this
// object to the embedded WebEngine document or its login dialogs.
#include <QClipboard>
#include <QGuiApplication>
#include <QIcon>
#include <QKeySequence>
#include <QMutex>
#include <QQmlApplicationEngine>
#include <QQmlContext>
#include <QQuickStyle>
#include <QQuickWindow>
#include <QtWebEngineCore/qtwebenginecoreglobal.h>
#include <QtWebEngineQuick/qtwebenginequickglobal.h>
#include <cstdlib>

using Request = void (*)(const char *, const char *);

class Host final : public QObject {
    Q_OBJECT
public:
    Q_PROPERTY(bool startSignIn MEMBER startSignIn CONSTANT)
    Q_PROPERTY(bool startDownloads MEMBER startDownloads CONSTANT)
    bool startSignIn{};
    bool startDownloads{};
    Request send;
    Mpris *mpris{};
    Q_INVOKABLE void request(const QString &action, const QString &args) {
        send(action.toUtf8(), args.toUtf8());
    }
    Q_INVOKABLE void media(const QString &args) {
        if (!mpris) return;
        JsonNode *node = json_from_string(args.toUtf8(), nullptr);
        if (node && JSON_NODE_HOLDS_OBJECT(node))
            mpris_update(mpris, json_node_get_object(node));
        if (node) json_node_unref(node);
    }
    Q_INVOKABLE QString key(int code, int modifiers) {
        return QKeySequence(QKeyCombination(Qt::KeyboardModifiers(modifiers), Qt::Key(code)))
            .toString(QKeySequence::PortableText);
    }
    Q_INVOKABLE void copyLink(const QString &url) {
        if (url.startsWith("https://music.apple.com/"))
            QGuiApplication::clipboard()->setText(url);
    }
signals:
    void reply(QString action, QString json, QString error);
    void control(QString action, double value);
};

static QMutex guard;
static Host *receiver;

extern "C" int gm_chromium_major() {
    return std::atoi(qWebEngineChromiumVersion());
}

extern "C" void gm_post(const char *action, const char *data, const char *error) {
    QMutexLocker lock(&guard);
    if (auto h = receiver) {
        QMetaObject::invokeMethod(h, [h, a=QString::fromUtf8(action),
                d=QString::fromUtf8(data), e=QString::fromUtf8(error)] {
            emit h->reply(a, d, e);
        }, Qt::QueuedConnection);
    }
}

extern "C" int gm_run(Request callback, const char *flags, int startPage) {
    if (*flags) qputenv("QTWEBENGINE_CHROMIUM_FLAGS", flags);
    int argc = 1;
    char name[] = "girlie-music";
    char *argv[] = {name, nullptr};
    QtWebEngineQuick::initialize();
    QGuiApplication app(argc, argv);
    app.setApplicationName("girlie-music");
    app.setApplicationDisplayName("Girlie Music");
    app.setOrganizationName("Novesce");
    app.setDesktopFileName("girlie-music");
    app.setWindowIcon(QIcon(":/assets/girlie-music.svg"));
    QQuickStyle::setStyle("Basic");
    Host h;
    h.send = callback;
    h.startSignIn = startPage == 1;
    h.startDownloads = startPage == 2;
    h.mpris = mpris_start([](const char *action, double value, void *p) {
        emit static_cast<Host *>(p)->control(QString::fromUtf8(action), value);
    }, &h);
    { QMutexLocker lock(&guard); receiver = &h; }
    QQmlApplicationEngine engine;
    engine.rootContext()->setContextProperty("host", &h);
    engine.load(QUrl("qrc:/qml/Main.qml"));
    int result = engine.rootObjects().isEmpty() ? 1 : app.exec();
    { QMutexLocker lock(&guard); receiver = nullptr; }
    if (h.mpris) mpris_stop(h.mpris);
    return result;
}

#include "qt.moc"
