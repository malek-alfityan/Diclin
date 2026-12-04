// index.js — the front door (index.html). Sends a signed-in user to their home page
// (Patient → My appointments, Secretary → Queue, Dentist → My day, Admin → Dashboard)
// and everyone else to the sign-in page. Nothing is shown.
// Kept in its own file (not inline in the page): the site's security policy allows
// only script files from the site itself.

import { currentUser, homeUrlFor } from '../core/auth.js';
import { appUrl } from '../core/config.js';

const user = currentUser();
location.replace(user ? homeUrlFor(user) : appUrl('login.html'));
