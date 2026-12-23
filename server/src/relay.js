// The relay as a plug: each kind answers iceServers(memberId, now) with what RTCPeerConnection wants. Only members of a room get it.
import { createHmac } from 'node:crypto';

const LIFE_MS = 2 * 3_600_000;

const KINDS = {
  none: () => ({ servers: [], renewMs: null }),
  // Any TURN service with a fixed name and password. Every player sees them: use a service that limits their use.
  static: ({ urls, username, credential }) => ({ servers: [{ urls, username, credential }], renewMs: null }),
  // coturn's use-auth-secret: the name is the time it ends, the password its signature. The secret never leaves the server.
  coturn: ({ urls, secret }, member, now) => {
    const username = `${Math.floor((now + LIFE_MS) / 1000)}:${member}`;
    const credential = createHmac('sha1', secret).update(username).digest('base64');
    return { servers: [{ urls, username, credential }], renewMs: LIFE_MS / 2 };
  },
};

export function makeRelay(settings) {
  const stun = settings.stun.length ? [{ urls: settings.stun }] : [];
  return {
    iceServers(member, now) {
      const { servers, renewMs } = KINDS[settings.kind](settings, member, now);
      return { servers: [...stun, ...servers], renewMs };
    },
  };
}
