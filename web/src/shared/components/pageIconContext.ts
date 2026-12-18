import { createContext, type ReactNode } from 'react';

/** Icon of the active route, provided by the shell and shown in the page banner. */
export const PageIconContext = createContext<ReactNode>(null);
