// SPDX-License-Identifier: GPL-3.0-only
#include "mpris.h"

#include <gio/gio.h>
#include <math.h>
#include <stdlib.h>
#include <string.h>

#define ROOT "org.mpris.MediaPlayer2"
#define PLAYER ROOT ".Player"
#define PATH "/org/mpris/MediaPlayer2"
#define PROPS "org.freedesktop.DBus.Properties"

static const char interfaces[] =
    "<node>"
    "<interface name='" ROOT "'>"
    "<method name='Raise'/><method name='Quit'/>"
    "<property name='CanQuit' type='b' access='read'/>"
    "<property name='CanRaise' type='b' access='read'/>"
    "<property name='HasTrackList' type='b' access='read'/>"
    "<property name='Identity' type='s' access='read'/>"
    "<property name='DesktopEntry' type='s' access='read'/>"
    "<property name='SupportedUriSchemes' type='as' access='read'/>"
    "<property name='SupportedMimeTypes' type='as' access='read'/>"
    "</interface>"
    "<interface name='" PLAYER "'>"
    "<method name='Play'/><method name='Pause'/><method name='PlayPause'/>"
    "<method name='Stop'/><method name='Previous'/><method name='Next'/>"
    "<method name='Seek'><arg type='x' name='Offset' direction='in'/></method>"
    "<method name='SetPosition'><arg type='o' name='TrackId' direction='in'/>"
    "<arg type='x' name='Position' direction='in'/></method>"
    "<method name='OpenUri'><arg type='s' name='Uri' direction='in'/></method>"
    "<signal name='Seeked'><arg type='x' name='Position'/></signal>"
    "<property name='PlaybackStatus' type='s' access='read'/>"
    "<property name='Metadata' type='a{sv}' access='read'/>"
    "<property name='Position' type='x' access='read'>"
    "<annotation name='" PROPS ".EmitsChangedSignal' value='false'/></property>"
    "<property name='Volume' type='d' access='readwrite'/>"
    "<property name='Rate' type='d' access='readwrite'/>"
    "<property name='MinimumRate' type='d' access='read'/>"
    "<property name='MaximumRate' type='d' access='read'/>"
    "<property name='CanGoNext' type='b' access='read'/>"
    "<property name='CanGoPrevious' type='b' access='read'/>"
    "<property name='CanPlay' type='b' access='read'/>"
    "<property name='CanPause' type='b' access='read'/>"
    "<property name='CanSeek' type='b' access='read'/>"
    "<property name='CanControl' type='b' access='read'/>"
    "</interface>"
    "</node>";

struct Mpris {
    MediaAction action;
    void *user_data;
    guint owner, registrations[2];
    GDBusConnection *bus;
    GVariant *metadata;
    char *track_id;
    gboolean playing;
    double volume;
    gint64 position, duration, updated, seek_target;
};

static const char *status(const Mpris *p)
{
    return !p->track_id ? "Stopped" : p->playing ? "Playing" : "Paused";
}

static gint64 position(const Mpris *p)
{
    gint64 elapsed = p->playing ? g_get_monotonic_time() - p->updated : 0;
    gint64 result = p->position + elapsed;
    return p->duration ? MIN(result, p->duration) : result;
}

static GVariant *property(GDBusConnection *bus, const char *sender, const char *path,
                          const char *interface, const char *name, GError **error, gpointer data)
{
    (void)bus; (void)sender; (void)path; (void)interface; (void)error;
    const Mpris *p = data;
    if (!strcmp(name, "Identity")) return g_variant_new_string("Girlie Music");
    if (!strcmp(name, "DesktopEntry")) return g_variant_new_string("girlie-music");
    if (!strcmp(name, "CanRaise") || !strcmp(name, "CanQuit") || !strcmp(name, "CanControl"))
        return g_variant_new_boolean(TRUE);
    if (!strcmp(name, "SupportedUriSchemes") || !strcmp(name, "SupportedMimeTypes"))
        return g_variant_new_strv(NULL, 0);
    if (!strcmp(name, "HasTrackList")) return g_variant_new_boolean(FALSE);
    if (!strcmp(name, "Metadata")) return g_variant_ref(p->metadata);
    if (!strcmp(name, "PlaybackStatus")) return g_variant_new_string(status(p));
    if (!strcmp(name, "Position")) return g_variant_new_int64(position(p));
    if (!strcmp(name, "Volume")) return g_variant_new_double(p->volume);
    if (!strcmp(name, "CanSeek")) return g_variant_new_boolean(p->duration > 0);
    if (g_str_has_prefix(name, "Can")) return g_variant_new_boolean(p->track_id != NULL);
    return g_variant_new_double(1.0); // Rate, MinimumRate and MaximumRate
}

static gboolean set_property(GDBusConnection *bus, const char *sender, const char *path,
                             const char *interface, const char *name, GVariant *value,
                             GError **error, gpointer data)
{
    (void)bus; (void)sender; (void)path; (void)interface;
    Mpris *p = data;
    double v = g_variant_get_double(value);
    if (!strcmp(name, "Volume") && isfinite(v)) {
        p->action("volume", CLAMP(v, 0., 1.), p->user_data);
        return TRUE;
    }
    if (!strcmp(name, "Rate")) {
        if (v == 1.) return TRUE;
        if (v == 0.) {
            p->action("pause", 0., p->user_data);
            return TRUE;
        }
    }
    g_set_error(error, G_DBUS_ERROR, G_DBUS_ERROR_INVALID_ARGS, "Unsupported %s", name);
    return FALSE;
}

static void method(GDBusConnection *bus, const char *sender, const char *path,
                   const char *interface, const char *name, GVariant *params,
                   GDBusMethodInvocation *call, gpointer data)
{
    (void)bus; (void)sender; (void)path; (void)interface;
    static const struct { const char *name, *action; } commands[] = {
        {"Raise", "raise"}, {"Quit", "quit"}, {"PlayPause", "toggle"}, {"Play", "play"},
        {"Pause", "pause"}, {"Stop", "stop"}, {"Next", "next"}, {"Previous", "previous"}
    };
    Mpris *p = data;
    for (guint i = 0; i < G_N_ELEMENTS(commands); ++i) {
        if (strcmp(name, commands[i].name)) continue;
        g_dbus_method_invocation_return_value(call, NULL);
        p->action(commands[i].action, 0., p->user_data);
        return;
    }
    if (!strcmp(name, "OpenUri")) {
        g_dbus_method_invocation_return_error(call, G_DBUS_ERROR, G_DBUS_ERROR_NOT_SUPPORTED,
                                              "Open music from Girlie Music");
        return;
    }

    // Offsets are signed microseconds. Check bounds before adding, and
    // ignore stale slider updates for tracks that are no longer playing.
    gint64 target;
    gboolean absolute = !strcmp(name, "SetPosition");
    if (absolute) {
        const char *id;
        g_variant_get(params, "(&ox)", &id, &target);
        if (g_strcmp0(id, p->track_id) || target > p->duration) target = -1;
    } else {
        g_variant_get(params, "(x)", &target);
    }
    g_dbus_method_invocation_return_value(call, NULL);
    if (!p->duration || (absolute && target < 0)) return;
    if (!absolute) {
        gint64 now = position(p);
        if (target > p->duration - now) {
            p->action("next", 0., p->user_data);
            return;
        }
        target = target < -now ? 0 : now + target;
    }
    p->seek_target = target;
    p->action("seek", (double)target / G_USEC_PER_SEC, p->user_data);
}

static void detach(Mpris *p)
{
    for (guint i = 0; i < G_N_ELEMENTS(p->registrations); ++i) {
        if (p->registrations[i]) {
            g_dbus_connection_unregister_object(p->bus, p->registrations[i]);
            p->registrations[i] = 0;
        }
    }
    g_clear_object(&p->bus);
}

static void connected(GDBusConnection *bus, const char *name, gpointer data)
{
    (void)name;
    static const GDBusInterfaceVTable vtable = {
        .method_call = method, .get_property = property, .set_property = set_property
    };
    Mpris *p = data;
    g_autoptr(GDBusNodeInfo) info = g_dbus_node_info_new_for_xml(interfaces, NULL);
    if (!info) return;
    p->bus = g_object_ref(bus);
    g_dbus_connection_set_exit_on_close(bus, FALSE);
    for (guint i = 0; i < G_N_ELEMENTS(p->registrations); ++i) {
        p->registrations[i] = g_dbus_connection_register_object(
            bus, PATH, info->interfaces[i], &vtable, p, NULL, NULL);
        if (!p->registrations[i]) {
            detach(p);
            return;
        }
    }
}

static void disconnected(GDBusConnection *bus, const char *name, gpointer data)
{
    (void)bus; (void)name;
    detach(data);
}

static void release(gpointer data)
{
    Mpris *p = data;
    g_variant_unref(p->metadata);
    g_free(p->track_id);
    g_free(p);
}

Mpris *mpris_start(MediaAction action, void *user_data)
{
    if (!action) return NULL;
    Mpris *p = g_new0(Mpris, 1);
    p->action = action;
    p->user_data = user_data;
    p->volume = 1.;
    p->seek_target = -1;
    p->metadata = g_variant_ref_sink(g_variant_new_array(G_VARIANT_TYPE("{sv}"), NULL, 0));
    p->owner = g_bus_own_name(G_BUS_TYPE_SESSION, ROOT ".girlie_music", G_BUS_NAME_OWNER_FLAGS_DO_NOT_QUEUE,
                              connected, NULL, disconnected, p, release);
    return p;
}

void mpris_stop(Mpris *p)
{
    if (!p) return;
    detach(p);
    g_bus_unown_name(p->owner);
}

static const char *field(JsonObject *obj, const char *key)
{
    JsonNode *node = obj ? json_object_get_member(obj, key) : NULL;
    if (!node || json_node_get_value_type(node) != G_TYPE_STRING) return "";
    const char *text = json_node_get_string(node);
    return text ? text : "";
}

// Only publish public Apple pages and cover art, never file paths or
// arbitrary URLs a desktop shell might try to fetch.
static gboolean public_link(const char *url, gboolean art)
{
    if (!g_str_has_prefix(url, "https://")) return FALSE;
    g_autoptr(GUri) uri = g_uri_parse(url, G_URI_FLAGS_NONE, NULL);
    if (!uri || g_uri_get_userinfo(uri) || g_uri_get_port(uri) != -1) return FALSE;
    const char *host = g_uri_get_host(uri);
    return host && (art ? g_str_has_suffix(host, ".mzstatic.com") : !strcmp(host, "music.apple.com"));
}

static GVariant *metadata(JsonObject *track, const char *id, gint64 length)
{
    GVariantBuilder dict;
    g_variant_builder_init(&dict, G_VARIANT_TYPE_VARDICT);
    if (id) {
        const char *artist = field(track, "artist");
        const char *url = field(track, "url");
        const char *art = field(track, "artwork");
        g_variant_builder_add(&dict, "{sv}", "mpris:trackid", g_variant_new_object_path(id));
        g_variant_builder_add(&dict, "{sv}", "xesam:title", g_variant_new_string(field(track, "title")));
        g_variant_builder_add(&dict, "{sv}", "xesam:album", g_variant_new_string(field(track, "album")));
        if (*artist) g_variant_builder_add(&dict, "{sv}", "xesam:artist", g_variant_new_strv(&artist, 1));
        if (length) g_variant_builder_add(&dict, "{sv}", "mpris:length", g_variant_new_int64(length));
        if (public_link(url, FALSE)) g_variant_builder_add(&dict, "{sv}", "xesam:url", g_variant_new_string(url));
        if (public_link(art, TRUE)) g_variant_builder_add(&dict, "{sv}", "mpris:artUrl", g_variant_new_string(art));
    }
    return g_variant_ref_sink(g_variant_builder_end(&dict));
}

static gint64 microseconds(JsonObject *state, const char *key)
{
    double seconds = json_object_get_double_member_with_default(state, key, 0.);
    if (!(seconds > 0. && seconds < (double)G_MAXINT64 / (2. * G_USEC_PER_SEC))) return 0;
    return (gint64)(seconds * G_USEC_PER_SEC + .5);
}

void mpris_update(Mpris *p, JsonObject *state)
{
    if (!p || !state) return;
    JsonNode *node = json_object_get_member(state, "track");
    JsonObject *track = node && JSON_NODE_HOLDS_OBJECT(node) ? json_node_get_object(node) : NULL;
    const char *id = field(track, "id");
    g_autofree char *fallback = NULL;
    if (!*id && *field(track, "title")) {
        fallback = g_strjoin("\n", field(track, "title"), field(track, "artist"), field(track, "album"), NULL);
        id = fallback;
    }
    g_autofree char *hash = *id ? g_compute_checksum_for_string(G_CHECKSUM_SHA256, id, -1) : NULL;
    char *path = hash ? g_strconcat(PATH "/track/", hash, NULL) : NULL;
    const char *before = status(p);
    gboolean changed = g_strcmp0(path, p->track_id) != 0;
    gboolean was_loaded = p->track_id != NULL;
    gboolean could_seek = p->duration > 0;
    gint64 last = p->position, expected = position(p);
    g_free(p->track_id);
    p->track_id = path;
    p->duration = path ? microseconds(state, "duration") : 0;
    p->position = path ? microseconds(state, "position") : 0;
    if (p->duration) p->position = MIN(p->position, p->duration);
    p->playing = path && json_object_get_boolean_member_with_default(state, "playing", FALSE);
    p->updated = g_get_monotonic_time();

    GVariantBuilder props;
    g_variant_builder_init(&props, G_VARIANT_TYPE_VARDICT);
    g_autoptr(GVariant) meta = metadata(track, path, p->duration);
    if (!g_variant_equal(p->metadata, meta)) {
        g_variant_unref(p->metadata);
        p->metadata = g_variant_ref(meta);
        g_variant_builder_add(&props, "{sv}", "Metadata", meta);
    }
    if (strcmp(before, status(p)))
        g_variant_builder_add(&props, "{sv}", "PlaybackStatus", g_variant_new_string(status(p)));
    double volume = json_object_get_double_member_with_default(state, "volume", p->volume);
    if (isfinite(volume) && p->volume != CLAMP(volume, 0., 1.)) {
        p->volume = CLAMP(volume, 0., 1.);
        g_variant_builder_add(&props, "{sv}", "Volume", g_variant_new_double(p->volume));
    }
    if (was_loaded != (path != NULL)) {
        const char *keys[] = {"CanGoNext", "CanGoPrevious", "CanPlay", "CanPause"};
        for (guint i = 0; i < G_N_ELEMENTS(keys); ++i)
            g_variant_builder_add(&props, "{sv}", keys[i], g_variant_new_boolean(path != NULL));
    }
    if (could_seek != (p->duration > 0))
        g_variant_builder_add(&props, "{sv}", "CanSeek", g_variant_new_boolean(p->duration > 0));
    g_autoptr(GVariant) delta = g_variant_ref_sink(g_variant_builder_end(&props));
    if (p->bus && g_variant_n_children(delta))
        g_dbus_connection_emit_signal(p->bus, NULL, PATH, PROPS, "PropertiesChanged",
            g_variant_new("(s@a{sv}as)", PLAYER, g_variant_ref(delta), NULL), NULL);

    // Position is polled, never a PropertiesChanged field. Signal a jump
    // only once the player has actually changed position.
    gboolean confirmed = p->seek_target >= 0 && llabs(p->position - p->seek_target) < G_USEC_PER_SEC;
    gboolean jumped = llabs(p->position - expected) > G_USEC_PER_SEC;
    if (!changed && p->bus && p->duration && p->position != last && (confirmed || jumped))
        g_dbus_connection_emit_signal(p->bus, NULL, PATH, PLAYER, "Seeked",
                                      g_variant_new("(x)", p->position), NULL);
    if (changed || confirmed || jumped) p->seek_target = -1;
}
