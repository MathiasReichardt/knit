import { createContext, useContext } from 'react'

/**
 * True inside an item the server refuses to write (a hand-written frontmatter
 * value it can't parse). The inline editors read it as `disabled`, so an edit
 * isn't offered only to fail on save.
 */
export const ItemReadOnlyContext = createContext(false)

export const useItemReadOnly = () => useContext(ItemReadOnlyContext)
