#pragma once

#include <json-glib/json-glib.h>

G_BEGIN_DECLS

typedef struct Mpris Mpris;
typedef void (*MediaAction)(const char *action, double value, void *user_data);

/* Call on the main context. State is borrowed only for this update.
 * Seek requests are absolute seconds. Volume ranges from zero to one. */
Mpris *mpris_start(MediaAction action, void *user_data);
void mpris_update(Mpris *player, JsonObject *state);
void mpris_stop(Mpris *player);

G_END_DECLS
