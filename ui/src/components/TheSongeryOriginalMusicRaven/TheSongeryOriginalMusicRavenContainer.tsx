import React, { useEffect, useState } from "react"
import { TheSongeryOriginalMusicBday } from "../TheSongeryOriginalMusicRavenBday/TheSongeryOriginalMusicBday";
import { TheSongeryOriginalMusicRaven } from "./TheSongeryOriginalMusicRaven"
import { TheSongeryOriginalMusicHalloweenContainer } from "../TheSongeryOriginalMusicRavenHalloween/TheSongeryOriginalMusicHalloweenContainer";
import { TheSongeryOriginalMusicRavenValentines } from "../TheSongeryOriginalMusicRavenValentines/TheSongeryOriginalMusicRavenValentines";
import { TheSongeryOriginalMusicRavenStPaddys } from "../TheSongeryOriginalMusicRavenStPaddys/TheSongeryOriginalMusicStPaddys";
import { TheSongeryOriginalMusicRavenXmas } from "../TheSongeryOriginalMusicRavenXmas/TheSongeryOriginalMusicRavenXmas";
import { StreamerSongListContainerV2 } from "../StreamerSongListContainerV2";
import { useThemeOverride } from "../../util/Query";

export interface IProps {
}

const THEMES = ["normal", "bday", "valentines", "halloween", "stpaddys", "xmas"] as const;
type Theme = typeof THEMES[number];

const isTheme = (value: string): value is Theme => (THEMES as readonly string[]).includes(value);

// Months are 0-based (0 = January). All ranges are inclusive, in local time.
const isBdayPeriod = (month: number, day: number) =>
    month === 7 && day >= 20 && day <= 31;      // Aug 20-31

const isValentinesPeriod = (month: number, day: number) =>
    month === 1 && day >= 12 && day <= 19;      // Feb 12-19

const isHalloweenPeriod = (month: number, day: number) =>
    (month === 8 && day >= 11) ||               // Sept 11-30
    month === 9 ||                              // All of October
    (month === 10 && day === 1);                // Nov 1

const isStPaddysPeriod = (month: number, day: number) =>
    month === 2 && day >= 2 && day <= 18;       // Mar 2-18

const isXmasPeriod = (month: number, day: number) =>
    (month === 10 && day >= 28) ||              // Nov 28-30
    month === 11 ||                             // All of December
    (month === 0 && day <= 10);                 // Jan 1-10

/** The theme for a date. When periods overlap, the first match wins. */
const themeForDate = (now: Date): Theme => {
    const month = now.getMonth();
    const day = now.getDate();
    if (isBdayPeriod(month, day)) return "bday";
    if (isValentinesPeriod(month, day)) return "valentines";
    if (isHalloweenPeriod(month, day)) return "halloween";
    if (isStPaddysPeriod(month, day)) return "stpaddys";
    if (isXmasPeriod(month, day)) return "xmas";
    return "normal";
}

export const TheSongeryOriginalMusicRavenContainer = (props: IProps) => {
    // `?theme=xmas` (or any of THEMES) forces a theme regardless of the date, for testing.
    const override = useThemeOverride();
    const forced = override && isTheme(override) ? override : null;
    const [dateTheme, setDateTheme] = useState<Theme>(() => themeForDate(new Date()));

    useEffect(() => {
        if (override && !forced) {
            console.warn(`Unknown theme "${override}"; using the date. Valid: ${THEMES.join(", ")}`);
        }
    }, [override, forced]);

    useEffect(() => {
        // Re-check every 10 s so a long-running browser source switches over at midnight.
        const interval = setInterval(() => setDateTheme(themeForDate(new Date())), 10000);
        return () => clearInterval(interval);
    }, []);

    const theme = forced ?? dateTheme;

    useEffect(() => {
        console.log({ theme, forced: !!forced });
    }, [theme, forced]);

    return <StreamerSongListContainerV2>
        {theme === "bday" ? <TheSongeryOriginalMusicBday /> :
         theme === "valentines" ? <TheSongeryOriginalMusicRavenValentines /> :
         theme === "halloween" ? <TheSongeryOriginalMusicHalloweenContainer /> :
         theme === "stpaddys" ? <TheSongeryOriginalMusicRavenStPaddys /> :
         theme === "xmas" ? <TheSongeryOriginalMusicRavenXmas /> :
         <TheSongeryOriginalMusicRaven />}
    </StreamerSongListContainerV2>
}
