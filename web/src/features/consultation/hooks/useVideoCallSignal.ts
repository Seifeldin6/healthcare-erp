import { useEffect, useState } from 'react';
import { chatSignalR } from '../api/chatSignalR';

export interface VideoCallSignal {
  /** How many times the call ended while this hook was subscribed. */
  endedCount: number;
}

/**
 * Video-call events for one chat room (Step 7) — a second listener on
 * the same SignalR room the chat already subscribes to (the service
 * supports several listeners per room; the chat keeps its own).
 *
 * STAFF-ONLY console: the only event this hook cares about is
 * `VideoCallEnded` (everyone in the room gets it — an open frame must
 * close when the pharmacist ends the call). The `IncomingVideoCall`
 * event is for the PATIENT only — the patient joins from the Flutter
 * mobile app — so this console deliberately ignores it: there is no
 * incoming-call state here at all.
 */
export function useVideoCallSignal(chatRoomId: string | null): VideoCallSignal {
  const [endedCount, setEndedCount] = useState(0);

  useEffect(() => {
    if (!chatRoomId) return;
    const unsubscribe = chatSignalR.subscribe(chatRoomId, (event) => {
      switch (event.type) {
        case 'videoCallEnded':
          setEndedCount((c) => c + 1);
          break;
        default:
          break;
      }
    });
    return unsubscribe;
  }, [chatRoomId]);

  return { endedCount };
}
